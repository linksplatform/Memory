using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using Xunit;

namespace Platform.Memory.Tests
{
    public class FileMappedResizableDirectMemoryTests
    {
        [Fact]
        public void InitialReservationOverflowLeavesTheFileUntouched()
        {
            var path = Path.GetTempFileName();
            try
            {
                File.WriteAllBytes(path, new byte[] { 42 });

                Assert.Throws<CapacityOverflowException>("minimumReservedCapacity",
                    () => new FileMappedResizableDirectMemory(path, long.MaxValue));
                Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void CannotOpenBackingFilePreservesTheOriginalIOException()
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "backing-file");

            var error = Assert.Throws<AllocationException>(() => new FileMappedResizableDirectMemory(path));
            Assert.IsAssignableFrom<IOException>(error.InnerException);
        }

        [Fact]
        public void FailedGrowthKeepsTheOriginalPointer() => AssertFailedGrowthKeepsTheOriginalPointer(Path.GetTempFileName());

        [Fact]
        public void FailedMappingAfterGrowthRestoresTheFileLength()
        {
            // tmpfs accepts a sparse length of long.MaxValue / 2, so the view creation fails after the file grows.
            const string tmpfs = "/dev/shm";
            if (!OperatingSystem.IsLinux() || !Directory.Exists(tmpfs))
            {
                return;
            }

            var path = Path.Combine(tmpfs, $"{nameof(FileMappedResizableDirectMemoryTests)}-{Guid.NewGuid():N}");
            File.WriteAllBytes(path, Array.Empty<byte>());
            AssertFailedGrowthKeepsTheOriginalPointer(path);
        }

        private static void AssertFailedGrowthKeepsTheOriginalPointer(string path)
        {
            try
            {
                using var memory = new FileMappedResizableDirectMemory(path);
                var capacity = memory.ReservedCapacity;
                var pointer = memory.Pointer;
                memory.UsedCapacity = 1;
                Marshal.WriteByte(pointer, 42);

                var exception = Record.Exception(() => memory.ReservedCapacity = long.MaxValue / 2);

                Assert.True(exception is AllocationException or CapacityOverflowException, exception?.ToString());
                Assert.Equal(capacity, memory.ReservedCapacity);
                Assert.Equal(1, memory.UsedCapacity);
                Assert.Equal(capacity, new FileInfo(path).Length);
                Assert.Equal(pointer, memory.Pointer);
                Assert.Equal(42, Marshal.ReadByte(pointer));
                Marshal.WriteByte(pointer, 43);

                memory.ReservedCapacity = 2 * capacity;

                Assert.Equal(2 * capacity, new FileInfo(path).Length);
                Assert.Equal(43, Marshal.ReadByte(memory.Pointer));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void FailedWindowsTruncationRestoresAUsableView()
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            var path = Path.GetTempFileName();
            try
            {
                using var memory = new FileMappedResizableDirectMemory(path, 2 * ResizableDirectMemoryBase.MinimumCapacity);
                var capacity = memory.ReservedCapacity;
                memory.UsedCapacity = 1;
                Marshal.WriteByte(memory.Pointer, 42);
                var cachedPointer = memory.Pointer;
                memory.PointerChanged += (_, current) => cachedPointer = current;

                using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var mapping = MemoryMappedFile.CreateFromFile(stream, null, 0,
                    MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: true))
                using (var view = mapping.CreateViewAccessor(0, capacity, MemoryMappedFileAccess.Read))
                {
                    var error = Assert.Throws<AllocationException>(() => memory.ReservedCapacity = capacity / 2);
                    Assert.IsAssignableFrom<IOException>(error.InnerException);
                    Assert.Equal(capacity, memory.ReservedCapacity);
                    Assert.Equal(1, memory.UsedCapacity);
                    Assert.Equal(capacity, stream.Length);
                    Assert.NotEqual(IntPtr.Zero, memory.Pointer);
                    Assert.Equal(memory.Pointer, cachedPointer);
                    Assert.Equal(42, Marshal.ReadByte(memory.Pointer));
                    Marshal.WriteByte(memory.Pointer, 43);
                    Assert.Equal(43, view.ReadByte(0));
                }

                memory.ReservedCapacity = capacity / 2;

                Assert.Equal(capacity / 2, new FileInfo(path).Length);
                Assert.Equal(memory.Pointer, cachedPointer);
                Assert.Equal(43, Marshal.ReadByte(memory.Pointer));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ShrinkingToZeroAllowsRegrowthAndTruncationOnDispose()
        {
            var path = Path.GetTempFileName();
            try
            {
                using (var memory = new FileMappedResizableDirectMemory(path))
                {
                    var capacity = memory.ReservedCapacity;
                    Marshal.WriteByte(memory.Pointer, checked((int)capacity - 1), 23);
                    memory.ReservedCapacity = capacity - 1;
                    Assert.Equal(capacity - 1, new FileInfo(path).Length);
                    Assert.NotEqual(IntPtr.Zero, memory.Pointer);

                    memory.ReservedCapacity = capacity;
                    Assert.Equal(0, Marshal.ReadByte(memory.Pointer, checked((int)capacity - 1)));

                    memory.ReservedCapacity = 0;
                    Assert.Equal(0, new FileInfo(path).Length);
                    Assert.Equal(IntPtr.Zero, memory.Pointer);

                    memory.ReservedCapacity = capacity;
                    Assert.Equal(0, Marshal.ReadByte(memory.Pointer, checked((int)capacity - 1)));
                    memory.UsedCapacity = 1;
                    Marshal.WriteByte(memory.Pointer, 42);
                    Assert.Equal(capacity, new FileInfo(path).Length);
                }

                Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(path));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
