using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Platform.Memory
{
    [SupportedOSPlatform("windows")]
    internal static class WindowsSparseFile
    {
        private const uint FileSupportsSparseFiles = 0x00000040;
        private const uint FsctlSetSparse = 0x000900C4;

        internal static SparseFileStatus TryEnable(SafeFileHandle file)
        {
            // Query the volume of the open file, including paths through mount points and links.
            if (GetVolumeInformationByHandle(file, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero,
                out var flags, IntPtr.Zero, 0) == 0)
            {
                return SparseFileStatus.VolumeQueryFailed;
            }
            if ((flags & FileSupportsSparseFiles) == 0)
            {
                return SparseFileStatus.Unsupported;
            }

            try
            {
                if ((File.GetAttributes(file) & FileAttributes.SparseFile) != 0)
                {
                    return SparseFileStatus.AlreadyEnabled;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The attribute lookup is an optimization. The control can still succeed.
            }

            // The file handle is synchronous. A null input buffer requests setting the sparse flag.
            return DeviceIoControl(file, FsctlSetSparse, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero) != 0
                ? SparseFileStatus.Enabled
                : SparseFileStatus.EnableFailed;
        }

        [DllImport("kernel32.dll", EntryPoint = "GetVolumeInformationByHandleW", ExactSpelling = true)]
        private static extern int GetVolumeInformationByHandle(SafeFileHandle file, IntPtr volumeName,
            uint volumeNameSize, IntPtr serialNumber, IntPtr maximumComponentLength, out uint flags,
            IntPtr fileSystemName, uint fileSystemNameSize);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern int DeviceIoControl(SafeFileHandle file, uint controlCode, IntPtr input,
            uint inputSize, IntPtr output, uint outputSize, out uint bytesReturned, IntPtr overlapped);
    }
}
