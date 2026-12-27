using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace Platform.Memory.Tests
{
    public class SparseMappedFileTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public unsafe void InitialReservationAndRepeatedGrowthLeaveTheZeroTailSparse(bool native)
        {
            const int initialCapacity = 16 * 1024 * 1024;
            const int finalCapacity = 2 * initialCapacity;
            var path = Path.GetTempFileName();
            try
            {
                var supportsSparseFiles = SupportsSparseFiles(path, initialCapacity);
                byte[] prefix = [11, 22, 33];
                var writtenOffset = prefix.Length;
                File.WriteAllBytes(path, prefix);

                var mapper = FileMappingTests.CreateMapper(native);
                using (var memory = new FileMappedResizableDirectMemory(path, mapper, initialCapacity))
                {
                    Assert.Equal(prefix.Length, memory.UsedCapacity);
                    Assert.Equal(initialCapacity, new FileInfo(path).Length);
                    var initial = new Span<byte>((void*)memory.Pointer, initialCapacity);
                    Assert.True(initial[..prefix.Length].SequenceEqual(prefix));
                    Assert.Equal(-1, initial[prefix.Length..].IndexOfAnyExcept((byte)0));
                    initial[writtenOffset] = 42;

                    memory.Reserve(finalCapacity - memory.Size);

                    var grown = new ReadOnlySpan<byte>((void*)memory.Pointer, finalCapacity);
                    Assert.True(grown[..prefix.Length].SequenceEqual(prefix));
                    Assert.Equal(42, grown[writtenOffset]);
                    Assert.Equal(-1, grown[(writtenOffset + 1)..].IndexOfAnyExcept((byte)0));
                    Assert.Equal(prefix.Length, memory.UsedCapacity);
                    memory.Resize(writtenOffset + 1);
                    memory.AsRawMemory<byte>().GrowZeroed(finalCapacity - memory.Size);
                }

                Assert.Equal(finalCapacity, new FileInfo(path).Length);
                if (supportsSparseFiles)
                {
                    var allocated = GetAllocatedBytes(path);
                    Assert.True(allocated < 1024 * 1024, $"Allocated {allocated} bytes for a {finalCapacity}-byte file.");
                    if (OperatingSystem.IsWindows())
                    {
                        Assert.True((File.GetAttributes(path) & FileAttributes.SparseFile) != 0);
                    }
                }

                using var reopened = new FileMappedResizableDirectMemory(path, mapper, FileAccess.Read);
                Assert.Equal(finalCapacity, reopened.UsedCapacity);
                var persisted = new ReadOnlySpan<byte>((void*)reopened.Pointer, finalCapacity);
                Assert.True(persisted[..prefix.Length].SequenceEqual(prefix));
                Assert.Equal(42, persisted[writtenOffset]);
                Assert.Equal(-1, persisted[(writtenOffset + 1)..].IndexOfAnyExcept((byte)0));
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static bool SupportsSparseFiles(string path, long probeLength)
        {
            if (OperatingSystem.IsWindows())
            {
                using var file = File.OpenHandle(path);
                if (GetVolumeInformationByHandle(file, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero,
                    out var flags, IntPtr.Zero, 0) == 0)
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                }

                const uint FileSupportsSparseFiles = 0x00000040;
                return (flags & FileSupportsSparseFiles) != 0;
            }

            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD())
            {
                using (var file = File.OpenHandle(path, access: FileAccess.Write))
                {
                    RandomAccess.SetLength(file, probeLength);
                }

                return GetAllocatedBytes(path) < 1024 * 1024;
            }

            return false;
        }

        private static long GetAllocatedBytes(string path)
        {
            if (OperatingSystem.IsWindows())
            {
                // This test uses files smaller than 4 GiB, so only the low word is needed.
                var allocated = GetCompressedFileSize(path, IntPtr.Zero);
                if (allocated == uint.MaxValue)
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                }
                return allocated;
            }

            var startInfo = new ProcessStartInfo("stat")
            {
                RedirectStandardOutput = true,
                ArgumentList = { OperatingSystem.IsLinux() ? "-c" : "-f", "%b", path }
            };
            using var stat = Process.Start(startInfo)!;
            var blocks = stat.StandardOutput.ReadToEnd();
            stat.WaitForExit();
            Assert.Equal(0, stat.ExitCode);
            return long.Parse(blocks, CultureInfo.InvariantCulture) * 512;
        }

        [DllImport("kernel32.dll", EntryPoint = "GetVolumeInformationByHandleW", ExactSpelling = true, SetLastError = true)]
        private static extern int GetVolumeInformationByHandle(SafeFileHandle file, IntPtr volumeName,
            uint volumeNameSize, IntPtr serialNumber, IntPtr maximumComponentLength, out uint flags,
            IntPtr fileSystemName, uint fileSystemNameSize);

        [DllImport("kernel32.dll", EntryPoint = "GetCompressedFileSizeW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern uint GetCompressedFileSize(string path, IntPtr highWord);
    }
}
