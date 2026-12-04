using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Platform.Memory
{
    internal static class FileMapping
    {
        internal static void ValidateAccess(FileAccess access)
        {
            if (access is not (FileAccess.Read or FileAccess.ReadWrite))
            {
                throw new ArgumentOutOfRangeException(nameof(access), "A file mapping requires read or read/write access.");
            }
        }

        internal static void ValidateCapacity(long capacity)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
            if ((ulong)capacity >= (ulong)nuint.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "The view exceeds the process address space.");
            }
        }

        internal static long GetFileLength(SafeFileHandle fileHandle, long capacity, FileAccess access)
        {
            ArgumentNullException.ThrowIfNull(fileHandle);
            ValidateCapacity(capacity);
            ValidateAccess(access);
            var fileLength = RandomAccess.GetLength(fileHandle);
            if (capacity > fileLength && !(OperatingSystem.IsWindows() && access == FileAccess.ReadWrite))
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "The view exceeds the length of the file.");
            }
            return fileLength;
        }

        internal static bool HasFlushRange(SafeBuffer view, long offset, long length)
        {
            ArgumentNullException.ThrowIfNull(view);
            ObjectDisposedException.ThrowIf(view.IsClosed, view);
            var capacity = (long)view.ByteLength;
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, capacity);
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(length, capacity - offset);
            return length != 0;
        }

        internal static unsafe void FlushRange(SafeBuffer view, long offset, long length, bool writable)
        {
            if (!HasFlushRange(view, offset, length) || !writable)
            {
                return;
            }

            byte* address = null;
            view.AcquirePointer(ref address);
            try
            {
                // msync requires a page-aligned address. All views start at file offset zero.
                var remainder = offset % Environment.SystemPageSize;
                var alignedAddress = (IntPtr)(address + (offset - remainder));
                var byteCount = (nuint)(length + remainder);

                if (OperatingSystem.IsWindows())
                {
                    if (FlushViewOfFile(alignedAddress, byteCount) != 0)
                    {
                        return;
                    }
                }
                else
                {
                    // MS_SYNC has different values in the Unix platform headers.
                    const int linuxMsSync = 0x04;
                    const int darwinMsSync = 0x10;
                    const int freeBsdMsSync = 0;
                    var flags = OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst()
                        || OperatingSystem.IsIOS() || OperatingSystem.IsTvOS()
                        ? darwinMsSync : OperatingSystem.IsFreeBSD() ? freeBsdMsSync : linuxMsSync;
                    if (MSync(alignedAddress, byteCount, flags) == 0)
                    {
                        return;
                    }
                }
                throw new IOException("Unable to flush the mapped byte range.", new Win32Exception(Marshal.GetLastPInvokeError()));
            }
            finally
            {
                view.ReleasePointer();
            }
        }

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int FlushViewOfFile(IntPtr address, nuint length);

        [DllImport("libc", EntryPoint = "msync", ExactSpelling = true, SetLastError = true)]
        private static extern int MSync(IntPtr address, nuint length, int flags);
    }
}
