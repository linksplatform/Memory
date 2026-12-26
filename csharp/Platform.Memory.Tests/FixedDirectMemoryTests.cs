using System;
using System.IO;
using Xunit;

namespace Platform.Memory.Tests
{
    public class FixedDirectMemoryTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TypedGrowthIsBoundedAndNeverMovesStorage(bool mapped)
        {
            var path = Path.GetTempFileName();
            try
            {
                using IFixedDirectMemory memory = mapped
                    ? new FileMappedFixedDirectMemory(path)
                    : new HeapFixedDirectMemory();
                var pointer = memory.Pointer;
                var capacity = memory.Size;
                var view = memory.AsRawMemory<int>();
                Assert.Equal(capacity / sizeof(int), view.Length);
                view.AsSpan()[^1] = 42;
                Assert.Throws<OverGrowException>(() => view.GrowFilled(1, 7));
                Assert.Equal(42, view.AsSpan()[^1]);
                view.Shrink(1);
                view.ShrinkToFit();
                view.GrowZeroed(1);
                Assert.Equal(0, view.AsSpan()[^1]);
                view.Clear();
                view.GrowFrom([3, 5]);
                Assert.Equal(5, view.Slice(1, 1)[0]);
                Assert.Throws<OverGrowException>(() => view.Reserve(capacity));
                Assert.Equal(2, view.Length);
                Assert.Equal(capacity, memory.Capacity);
                Assert.Equal(pointer, memory.Pointer);
                memory.Dispose();
                Assert.Throws<ObjectDisposedException>(() => view.Length);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ReopeningWithDefaultCapacityPreservesTheEntireFile()
        {
            var path = Path.GetTempFileName();
            try
            {
                var size = 2 * FixedDirectMemoryBase.MinimumCapacity;
                using (var first = new FileMappedFixedDirectMemory(path, size))
                {
                    first.AsRawMemory<byte>().AsSpan()[^1] = 42;
                    first.Flush();
                }
                using var second = new FileMappedFixedDirectMemory(path);
                Assert.Equal(size, second.Size);
                Assert.Equal(42, second.AsRawMemory<byte>().AsSpan()[^1]);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
