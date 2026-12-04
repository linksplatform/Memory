using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Platform.Memory
{
    /// <summary>Provides a fixed-capacity, zero-initialized virtual memory region on Windows, Linux, and macOS.</summary>
    /// <remarks>
    /// The address is stable until the region is released. Linux and macOS supply pages on first access.
    /// Windows commits pages intersecting a requested range before invoking its callback.
    /// The caller coordinates overlapping reads and writes.
    /// </remarks>
    public sealed class DemandPagedMemory : IDisposable
    {
        private const uint MemCommit = 0x1000;
        private const uint MemReserve = 0x2000;
        private const uint MemRelease = 0x8000;
        private const uint PageReadWrite = 0x04;
        private const int ProtReadWrite = 0x03;
        private const int MapPrivate = 0x02;
        private const int LinuxMapAnonymous = 0x20;
        private const int MacOsMapAnonymous = 0x1000;

        private readonly Mapping _mapping;
        private int _disposed;

        /// <summary>Creates a region with the specified maximum byte capacity.</summary>
        /// <param name="capacity">A positive byte count that fits in the process address space.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is outside the supported range.</exception>
        /// <exception cref="IOException">The operating system could not create the region.</exception>
        /// <exception cref="PlatformNotSupportedException">The operating system is unsupported.</exception>
        public DemandPagedMemory(long capacity)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(capacity, (long)nint.MaxValue);
            _mapping = new Mapping((nuint)capacity);
            Capacity = capacity;
        }

        /// <summary>Gets the exact byte capacity, excluding any page alignment padding.</summary>
        public long Capacity { get; }

        /// <summary>Invokes a synchronous callback with a writable span over the requested byte range.</summary>
        /// <remarks>
        /// The mapping remains alive through the callback, including if disposed during the callback.
        /// An unmanaged pointer obtained from the span may be used within that range during the callback.
        /// </remarks>
        /// <param name="offset">The zero-based byte offset.</param>
        /// <param name="length">The number of bytes to access. Zero is valid, including at the end of the region.</param>
        /// <param name="action">The callback receiving the span.</param>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The requested range exceeds the region.</exception>
        /// <exception cref="ObjectDisposedException">The region is disposed.</exception>
        /// <exception cref="IOException">Windows could not commit the requested range.</exception>
        public unsafe void Access(long offset, int length, Action<Span<byte>> action)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            ArgumentNullException.ThrowIfNull(action);
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, Capacity);
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            if (length > Capacity - offset)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }

            byte* address = null;
            _mapping.AcquirePointer(ref address);
            try
            {
                if (length == 0)
                {
                    action(Span<byte>.Empty);
                    return;
                }

                var start = address + (nint)offset;
                if (OperatingSystem.IsWindows() &&
                    VirtualAlloc((IntPtr)start, (nuint)length, MemCommit, PageReadWrite) == IntPtr.Zero)
                {
                    throw MappingError("VirtualAlloc(MEM_COMMIT)");
                }
                action(new Span<byte>(start, length));
            }
            finally
            {
                _mapping.ReleasePointer();
            }
        }

        /// <summary>Releases the region after any active callbacks finish.</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _mapping.Dispose();
            }
        }

        private static IOException MappingError(string operation) =>
            new($"Demand-paged memory failed in {operation}.", new Win32Exception(Marshal.GetLastPInvokeError()));

        private sealed class Mapping : SafeBuffer
        {
            internal Mapping(nuint capacity) : base(ownsHandle: true)
            {
                Initialize((ulong)capacity);
                if (OperatingSystem.IsWindows())
                {
                    var address = VirtualAlloc(IntPtr.Zero, capacity, MemReserve, PageReadWrite);
                    if (address == IntPtr.Zero)
                    {
                        throw MappingError("VirtualAlloc(MEM_RESERVE)");
                    }
                    SetHandle(address);
                }
                else if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
                {
                    var anonymous = OperatingSystem.IsMacOS() ? MacOsMapAnonymous : LinuxMapAnonymous;
                    var address = MMap(IntPtr.Zero, capacity, ProtReadWrite, MapPrivate | anonymous, -1, 0);
                    if (address == -1)
                    {
                        throw MappingError("mmap");
                    }
                    SetHandle(address);
                }
                else
                {
                    throw new PlatformNotSupportedException("Demand-paged memory supports Windows, Linux, and macOS.");
                }
            }

            protected override bool ReleaseHandle() => OperatingSystem.IsWindows()
                ? VirtualFree(handle, 0, MemRelease) != 0
                : MUnmap(handle, (nuint)ByteLength) == 0;
        }

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern IntPtr VirtualAlloc(IntPtr address, nuint size, uint allocation, uint protection);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int VirtualFree(IntPtr address, nuint size, uint freeType);

        [DllImport("libc", EntryPoint = "mmap", ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr MMap(IntPtr address, nuint length, int protection, int flags, int fileDescriptor, nint offset);

        [DllImport("libc", EntryPoint = "munmap", ExactSpelling = true)]
        private static extern int MUnmap(IntPtr address, nuint length);
    }
}
