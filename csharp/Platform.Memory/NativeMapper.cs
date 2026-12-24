using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Platform.Memory
{
    /// <summary>Maps file views and anonymous virtual memory using native Windows, Linux, and macOS operating system calls.</summary>
    public sealed class NativeMapper : IMapper, IVirtualMemoryMapper
    {
        private const uint PageReadOnly = 0x02;
        private const uint PageReadWrite = 0x04;
        private const uint FileMapWrite = 0x02;
        private const uint FileMapRead = 0x04;
        internal const int ProtRead = 0x01;
        internal const int ProtWrite = 0x02;
        private const int MapShared = 0x01;
        private const int MremapMayMove = 0x01;

        /// <inheritdoc/>
        /// <exception cref="PlatformNotSupportedException">The operating system is not Windows, Linux, or macOS.</exception>
        public SafeBuffer Map(SafeFileHandle fileHandle, long capacity, FileAccess access)
        {
            var fileLength = FileMapping.GetFileLength(fileHandle, capacity, access);
            var view = new View(capacity, access);
            if (OperatingSystem.IsWindows())
            {
                var mappingLength = (ulong)Math.Max(fileLength, capacity);
                using var mapping = CreateFileMapping(fileHandle, IntPtr.Zero,
                    access == FileAccess.Read ? PageReadOnly : PageReadWrite,
                    (uint)(mappingLength >> 32), (uint)mappingLength, IntPtr.Zero);
                if (mapping.IsInvalid)
                {
                    throw MappingError("CreateFileMappingW");
                }

                var address = MapViewOfFile(mapping, access == FileAccess.Read ? FileMapRead : FileMapWrite, 0, 0, (nuint)capacity);
                if (address == IntPtr.Zero)
                {
                    throw MappingError("MapViewOfFile");
                }
                view.SetAddress(address);
            }
            else if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                var protection = access == FileAccess.Read ? ProtRead : ProtRead | ProtWrite;
                var address = MMap(IntPtr.Zero, (nuint)capacity, protection, MapShared, fileHandle, 0);
                if (address == -1)
                {
                    throw MappingError("mmap");
                }
                view.SetAddress(address);
            }
            else
            {
                throw new PlatformNotSupportedException("Native file mapping is supported on Windows, Linux, and macOS.");
            }
            return view;
        }

        /// <inheritdoc/>
        public void Unmap(SafeBuffer view) => GetView(view).Dispose();

        /// <inheritdoc/>
        public void Flush(SafeBuffer view)
        {
            var nativeView = GetView(view);
            FileMapping.FlushRange(nativeView, 0, (long)nativeView.ByteLength, nativeView.Access == FileAccess.ReadWrite);
        }

        /// <inheritdoc/>
        public void Flush(SafeBuffer view, long offset, long length)
        {
            var nativeView = GetView(view);
            FileMapping.FlushRange(nativeView, offset, length, nativeView.Access == FileAccess.ReadWrite);
        }

        /// <inheritdoc/>
        public VirtualMemoryReservation ReserveAddressSpace(long capacity) => NativeAnonymousMemory.ReserveAddressSpace(capacity);

        internal static bool TryGrow(SafeBuffer view, long capacity) => OperatingSystem.IsLinux() && GetView(view).TryRemap(capacity);

        private static View GetView(SafeBuffer view) => view as View ??
            throw new ArgumentException("The view belongs to a different mapping backend.", nameof(view));

        private static IOException MappingError(string operation) =>
            new($"Native file mapping failed in {operation}.", new Win32Exception(Marshal.GetLastPInvokeError()));

        private sealed class View : SafeBuffer
        {
            internal View(long capacity, FileAccess access) : base(ownsHandle: true)
            {
                Initialize((ulong)capacity);
                Access = access;
            }

            internal FileAccess Access { get; }

            internal void SetAddress(IntPtr address) => SetHandle(address);

            internal bool TryRemap(long capacity)
            {
                IntPtr address;
                try
                {
                    address = MRemap(this, (nuint)ByteLength, (nuint)capacity, MremapMayMove);
                }
                catch (EntryPointNotFoundException)
                {
                    return false;
                }
                if (address == -1)
                {
                    return false;
                }

                SetHandle(address);
                Initialize((ulong)capacity);
                return true;
            }

            protected override bool ReleaseHandle() => OperatingSystem.IsWindows()
                ? UnmapViewOfFile(handle) != 0
                : MUnmap(handle, (nuint)ByteLength) == 0;
        }

        [DllImport("kernel32.dll", EntryPoint = "CreateFileMappingW", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern SafeMemoryMappedFileHandle CreateFileMapping(SafeFileHandle file,
            IntPtr attributes, uint protection, uint sizeHigh, uint sizeLow, IntPtr name);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern IntPtr MapViewOfFile(SafeMemoryMappedFileHandle mapping, uint access,
            uint offsetHigh, uint offsetLow, nuint length);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int UnmapViewOfFile(IntPtr address);

        // The marshaller holds the Unix file descriptor open for the duration of mmap.
        [DllImport("libc", EntryPoint = "mmap", ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr MMap(IntPtr address, nuint length, int protection, int flags, SafeFileHandle fileDescriptor, nint offset);

        [DllImport("libc", EntryPoint = "mremap", ExactSpelling = true)]
        private static extern IntPtr MRemap(SafeBuffer address, nuint oldLength, nuint newLength, int flags);

        [DllImport("libc", EntryPoint = "munmap", ExactSpelling = true)]
        internal static extern int MUnmap(IntPtr address, nuint length);
    }
}
