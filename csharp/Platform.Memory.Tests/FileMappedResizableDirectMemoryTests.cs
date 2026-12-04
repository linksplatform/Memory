using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

#pragma warning disable CS0618 // Exercise the compatibility setters for explicit capacity changes.

namespace Platform.Memory.Tests
{
    public class FileMappedResizableDirectMemoryTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReopeningAPageAlignedFileDoesNotReserveAnExtraPage(bool native)
        {
            var path = Path.GetTempFileName();
            try
            {
                var contents = new byte[2 * Environment.SystemPageSize];
                contents[0] = 17;
                contents[^1] = 42;
                File.WriteAllBytes(path, contents);

                using (var memory = new FileMappedResizableDirectMemory(path, FileMappingTests.CreateMapper(native), FileAccess.ReadWrite))
                {
                    Assert.Equal(contents.Length, memory.UsedCapacity);
                    Assert.Equal(contents.Length, memory.ReservedCapacity);
                    Assert.Equal(contents.Length, new FileInfo(path).Length);
                    Assert.Equal(contents, memory.AsReadOnlySpan<byte>().ToArray());
                }

                Assert.Equal(contents, File.ReadAllBytes(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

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

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FlushesAnUnalignedRangeAcrossPagesAndSyncsTheFile(bool native)
        {
            var path = Path.GetTempFileName();
            var pageSize = Environment.SystemPageSize;
            var offset = pageSize - 1;
            var bytes = new byte[] { 42, 43, 44 };
            try
            {
                using (var memory = new FileMappedResizableDirectMemory(path, FileMappingTests.CreateMapper(native), 3 * pageSize))
                {
                    Marshal.Copy(bytes, 0, memory.Pointer + offset, bytes.Length);
                    memory.Flush(offset, bytes.Length);
                    memory.UsedCapacity = offset + bytes.Length;

                    memory.ReservedCapacity = memory.UsedCapacity;
                    memory.Flush(memory.ReservedCapacity - 1, 1);
                    memory.Flush(memory.ReservedCapacity, 0);
                    memory.Flush();
                    memory.Sync();
                }

                var contents = File.ReadAllBytes(path);
                Assert.Equal(offset + bytes.Length, contents.Length);
                Assert.Equal(bytes, contents[offset..]);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void RejectsRangesOutsideTheViewAndSupportsAnEmptyReservation()
        {
            var path = Path.GetTempFileName();
            try
            {
                using var memory = new FileMappedResizableDirectMemory(path);
                var capacity = memory.ReservedCapacity;

                Assert.Throws<ArgumentOutOfRangeException>("offset", () => memory.Flush(-1, 0));
                Assert.Throws<ArgumentOutOfRangeException>("offset", () => memory.Flush(capacity + 1, 0));
                Assert.Throws<ArgumentOutOfRangeException>("length", () => memory.Flush(0, -1));
                Assert.Throws<ArgumentOutOfRangeException>("length", () => memory.Flush(capacity, 1));
                Assert.Throws<ArgumentOutOfRangeException>("length", () => memory.Flush(1, long.MaxValue));

                memory.ReservedCapacity = 0;
                memory.Flush();
                memory.Flush(0, 0);
                memory.Sync();
                Assert.Throws<ArgumentOutOfRangeException>("length", () => memory.Flush(0, 1));
                Assert.Equal(0, new FileInfo(path).Length);

                memory.Dispose();
                Assert.Throws<ObjectDisposedException>(memory.Flush);
                Assert.Throws<ObjectDisposedException>(() => memory.Flush(0, 0));
                Assert.Throws<ObjectDisposedException>(memory.Sync);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DisposalTruncatesTheFileWithOrWithoutFlushing(bool flushOnDispose)
        {
            var path = Path.GetTempFileName();
            try
            {
                using (var memory = flushOnDispose
                    ? new FileMappedResizableDirectMemory(path)
                    : new FileMappedResizableDirectMemory(path) { FlushOnDispose = false })
                {
                    Assert.Equal(flushOnDispose, memory.FlushOnDispose);
                    Assert.Equal(Environment.SystemPageSize, memory.ReservedCapacity);
                    Assert.Equal(memory.ReservedCapacity, new FileInfo(path).Length);
                    memory.UsedCapacity = 1;
                    Marshal.WriteByte(memory.Pointer, 42);
                }

                Assert.Equal(1, new FileInfo(path).Length);
                if (flushOnDispose)
                {
                    using var reopened = new FileMappedResizableDirectMemory(path, FileAccess.Read);
                    Assert.Equal(1, reopened.UsedCapacity);
                    Assert.Equal(new byte[] { 42 }, reopened.AsReadOnlySpan<byte>().ToArray());
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact(Timeout = 10000)]
        public async Task AsyncFlushHonorsCancellation()
        {
            using var memory = new TemporaryFileMappedResizableDirectMemory();
            Assert.False(memory.FlushOnDispose);
            await memory.FlushAsync(TestContext.Current.CancellationToken);

            var canceled = new CancellationToken(canceled: true);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => memory.FlushAsync(canceled));

            memory.Dispose();
            await Assert.ThrowsAsync<ObjectDisposedException>(() => memory.FlushAsync(TestContext.Current.CancellationToken));
        }

        [Fact(Timeout = 10000)]
        public async Task PeriodicFlushCanBeCanceledRestartedAndStoppedByDisposal()
        {
            using var memory = new TemporaryFileMappedResizableDirectMemory();
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            var interval = TimeSpan.FromHours(1);
            var periodicFlush = memory.FlushPeriodicallyAsync(interval, cancellation.Token);
            Assert.False(periodicFlush.IsCompleted);
            await Assert.ThrowsAsync<InvalidOperationException>(() => memory.FlushPeriodicallyAsync(interval, cancellation.Token));

            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => periodicFlush);

            var restarted = memory.FlushPeriodicallyAsync(interval, TestContext.Current.CancellationToken);
            Assert.False(restarted.IsCompleted);

            memory.Dispose();
            await restarted;
            await Assert.ThrowsAsync<ObjectDisposedException>(() => memory.FlushPeriodicallyAsync(interval, TestContext.Current.CancellationToken));
        }

        [Theory(Timeout = 10000)]
        [InlineData(false)]
        [InlineData(true)]
        public async Task PeriodicFlushContinuesAfterRemapping(bool native)
        {
            using var memory = new TemporaryFileMappedResizableDirectMemory(FileMappingTests.CreateMapper(native), Environment.SystemPageSize);
            Assert.False(memory.FlushOnDispose);
            var cancellationToken = TestContext.Current.CancellationToken;
            var pageSize = Environment.SystemPageSize;
            var periodicFlush = memory.FlushPeriodicallyAsync(TimeSpan.FromMilliseconds(10), cancellationToken);

            memory.ReservedCapacity = 0;
            await Task.Delay(50, cancellationToken);
            memory.ReservedCapacity = 2 * pageSize;
            await Task.Delay(50, cancellationToken);
            Assert.False(periodicFlush.IsCompleted);

            memory.Dispose();
            await periodicFlush;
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

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FailedWindowsTruncationRestoresAUsableView(bool native)
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            var path = Path.GetTempFileName();
            try
            {
                using var memory = new FileMappedResizableDirectMemory(path, FileMappingTests.CreateMapper(native),
                    2 * ResizableDirectMemoryBase.MinimumCapacity);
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

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ShrinkingToZeroAllowsRegrowthAndTruncationOnDispose(bool native)
        {
            var path = Path.GetTempFileName();
            try
            {
                using (var memory = new FileMappedResizableDirectMemory(path, FileMappingTests.CreateMapper(native), FileAccess.ReadWrite))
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

                    var error = Record.Exception(() => memory.ReservedCapacity = long.MaxValue / 2);
                    Assert.True(error is AllocationException or CapacityOverflowException, error?.ToString());
                    Assert.Equal(0, memory.ReservedCapacity);
                    memory.Sync();
                    Assert.Equal(0, new FileInfo(path).Length);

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
