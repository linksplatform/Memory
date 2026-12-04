using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using static Platform.Memory.NativeMapper;

namespace Platform.Memory
{
    internal static class NativeAnonymousMemory
    {
        private const uint MemCommit = 0x1000;
        private const uint MemReserve = 0x2000;
        private const uint MemDecommit = 0x4000;
        private const uint MemRelease = 0x8000;
        private const uint PageNoAccess = 0x01;
        private const uint PageReadWrite = 0x04;
        private const int ProtNone = 0;
        private const int MapPrivate = 0x02;
        private const int MapFixed = 0x10;
        private const int MapAnonymousLinux = 0x20;
        private const int MapAnonymousMacOS = 0x1000;

        internal static VirtualMemoryReservation ReserveAddressSpace(long capacity)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
            if (capacity > nint.MaxValue || capacity % Environment.SystemPageSize != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "The range must fit the address space and consist of whole pages.");
            }

            var windows = OperatingSystem.IsWindows();
            if (!windows && !OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
            {
                throw new PlatformNotSupportedException("Native anonymous mapping is supported on Windows, Linux, and macOS.");
            }

            var reservation = new AnonymousReservation((nuint)capacity, windows);
            reservation.Reserve();
            return reservation;
        }

        private sealed class AnonymousReservation(nuint capacity, bool windows) : VirtualMemoryReservation
        {
            private static int AnonymousFlags => MapPrivate | (OperatingSystem.IsMacOS() ? MapAnonymousMacOS : MapAnonymousLinux);

            internal void Reserve()
            {
                if (windows)
                {
                    var address = VirtualAlloc(IntPtr.Zero, capacity, MemReserve, PageNoAccess);
                    if (address == IntPtr.Zero)
                    {
                        throw AnonymousMappingError("VirtualAlloc (MEM_RESERVE)");
                    }
                    SetHandle(address);
                    return;
                }

                var mapping = MapAnonymous(IntPtr.Zero, capacity, ProtNone, AnonymousFlags, -1, 0);
                if (mapping == -1)
                {
                    throw AnonymousMappingError("mmap");
                }
                SetHandle(mapping);
            }

            protected internal override void Commit(long offset, long length)
            {
                var address = handle + (nint)offset;
                if (windows)
                {
                    if (VirtualAlloc(address, (nuint)length, MemCommit, PageReadWrite) == IntPtr.Zero)
                    {
                        throw AnonymousMappingError("VirtualAlloc (MEM_COMMIT)");
                    }
                }
                else if (MProtect(address, (nuint)length, ProtRead | ProtWrite) != 0)
                {
                    throw AnonymousMappingError("mprotect");
                }
            }

            protected internal override void Decommit(long offset, long length)
            {
                var address = handle + (nint)offset;
                if (windows)
                {
                    if (VirtualFree(address, (nuint)length, MemDecommit) == 0)
                    {
                        throw AnonymousMappingError("VirtualFree (MEM_DECOMMIT)");
                    }
                }
                // Replace only pages inside our own range. New anonymous pages read as zero after Commit.
                else if (MapAnonymous(address, (nuint)length, ProtNone, AnonymousFlags | MapFixed, -1, 0) == -1)
                {
                    throw AnonymousMappingError("mmap (MAP_FIXED)");
                }
            }

            protected override bool ReleaseHandle() => windows
                ? VirtualFree(handle, 0, MemRelease) != 0
                : MUnmap(handle, capacity) == 0;
        }

        private static IOException AnonymousMappingError(string operation) =>
            new($"Native anonymous mapping failed in {operation}.", new Win32Exception(Marshal.GetLastPInvokeError()));

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern IntPtr VirtualAlloc(IntPtr address, nuint length, uint allocation, uint protection);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int VirtualFree(IntPtr address, nuint length, uint freeType);

        [DllImport("libc", EntryPoint = "mmap", ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr MapAnonymous(IntPtr address, nuint length, int protection, int flags, int fileDescriptor, nint offset);

        [DllImport("libc", EntryPoint = "mprotect", ExactSpelling = true, SetLastError = true)]
        private static extern int MProtect(IntPtr address, nuint length, int protection);
    }
}
