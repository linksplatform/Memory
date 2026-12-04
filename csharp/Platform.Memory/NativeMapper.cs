using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Platform.Memory
{
    /// <summary>Maps file views using native Windows, Linux, and macOS operating system calls.</summary>
    public sealed partial class NativeMapper : IMapper
    {
        private const uint PageReadOnly = 0x02;
        private const uint PageReadWrite = 0x04;
        private const uint FileMapWrite = 0x02;
        private const uint FileMapRead = 0x04;
        private const int ProtRead = 0x01;
        private const int ProtWrite = 0x02;
        private const int MapShared = 0x01;
        private const int MremapMayMove = 0x01;
        private const int LinuxMsSync = 0x04;
        private const int MacOsMsSync = 0x10;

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
                var fileReference = false;
                try
                {
                    fileHandle.DangerousAddRef(ref fileReference);
                    var protection = access == FileAccess.Read ? ProtRead : ProtRead | ProtWrite;
                    var address = MMap(IntPtr.Zero, (nuint)capacity, protection, MapShared,
                        fileHandle.DangerousGetHandle().ToInt32(), 0);
                    if (address == -1)
                    {
                        throw MappingError("mmap");
                    }
                    view.SetAddress(address);
                }
                finally
                {
                    if (fileReference)
                    {
                        fileHandle.DangerousRelease();
                    }
                }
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
            ObjectDisposedException.ThrowIf(nativeView.IsClosed, nativeView);
            if (nativeView.Access == FileAccess.Read)
            {
                return;
            }

            if (OperatingSystem.IsWindows())
            {
                if (FlushViewOfFile(nativeView, (nuint)nativeView.ByteLength) == 0)
                {
                    throw MappingError("FlushViewOfFile");
                }
            }
            else if (MSync(nativeView, (nuint)nativeView.ByteLength, OperatingSystem.IsMacOS() ? MacOsMsSync : LinuxMsSync) != 0)
            {
                throw MappingError("msync");
            }
        }

        internal static bool TryGrow(SafeBuffer view, long capacity) => OperatingSystem.IsLinux() && GetView(view).TryGrow(capacity);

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

            internal bool TryGrow(long capacity)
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

        [LibraryImport("kernel32.dll", EntryPoint = "CreateFileMappingW", SetLastError = true)]
        private static partial SafeMemoryMappedFileHandle CreateFileMapping(SafeFileHandle file,
            IntPtr attributes, uint protection, uint sizeHigh, uint sizeLow, IntPtr name);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        private static partial IntPtr MapViewOfFile(SafeMemoryMappedFileHandle mapping, uint access,
            uint offsetHigh, uint offsetLow, nuint length);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        private static partial int FlushViewOfFile(SafeBuffer address, nuint length);

        [LibraryImport("kernel32.dll")]
        private static partial int UnmapViewOfFile(IntPtr address);

        [LibraryImport("libc", EntryPoint = "mmap", SetLastError = true)]
        private static partial IntPtr MMap(IntPtr address, nuint length, int protection, int flags, int fileDescriptor, nint offset);

        [LibraryImport("libc", EntryPoint = "mremap")]
        private static partial IntPtr MRemap(SafeBuffer address, nuint oldLength, nuint newLength, int flags);

        [LibraryImport("libc", EntryPoint = "msync", SetLastError = true)]
        private static partial int MSync(SafeBuffer address, nuint length, int flags);

        [LibraryImport("libc", EntryPoint = "munmap")]
        private static partial int MUnmap(IntPtr address, nuint length);
    }
}
