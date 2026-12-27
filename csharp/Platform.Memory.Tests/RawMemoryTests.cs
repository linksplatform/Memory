using System;
using System.IO;
using System.Runtime.InteropServices;
using Xunit;

namespace Platform.Memory.Tests
{
    public class RawMemoryTests
    {
        [Fact]
        public void ExactCapacitySkipsGrowthStepAndKeepsElementsInitialized()
        {
            using var storage = new HeapResizableDirectMemory { GrowthStep = 8192 };
            storage.ShrinkToFit();
            var values = new RawMemory<int>(storage);
            values.ReserveExact(3);
            Assert.Equal(3, values.Capacity);
            values.ResizeWith(2, index => (int)index + 1);
            Assert.Equal(1, values.SpareCapacity);
            Assert.Throws<CapacityBelowUsedException>(() => values.SetCapacity(1));
            values.ResizeZeroed(1);
            values.ResizeZeroed(3);
            Assert.Equal(new[] { 1, 0, 0 }, values.AsSpan().ToArray());
            values.ResizeWith(1, _ => throw new InvalidOperationException());
            values.SetCapacity(1);
            Assert.Equal(1, values.Capacity);
        }

        [Fact]
        public void BorrowedSliceIsFixedAndSharesItsBackingArray()
        {
            int[] source = [1, 2, 3, 4];
            using var view = new ArrayMemoryAsDirectMemoryAdapter<int>(source.AsMemory(1, 2));
            var values = view.AsRawMemory<int>();
            values.Clear();
            values.GrowFilled(2, 7);
            Assert.Throws<OverGrowException>(() => values.GrowZeroed(1));
            Assert.Equal(new[] { 1, 7, 7, 4 }, source);
        }

        [Theory]
        [InlineData("heap")]
        [InlineData("mapped")]
        [InlineData("temporary")]
        public void ZeroedGrowthAfterShrinkClearsStaleBytesWithinTheSameReservation(string backend)
        {
            var path = backend == "mapped" ? Path.GetTempFileName() : null;
            try
            {
                using IResizableDirectMemory storage = backend switch
                {
                    "heap" => new HeapResizableDirectMemory(0, zeroInitialize: false),
                    "mapped" => new FileMappedResizableDirectMemory(path!),
                    _ => new TemporaryFileMappedResizableDirectMemory()
                };
                Marshal.WriteInt64(storage.Pointer, 0);
                Marshal.WriteByte(storage.Pointer, 0, 7);
                Marshal.WriteByte(storage.Pointer, 7, 42);
                storage.Resize(8);
                var memory = storage.AsRawMemory<byte>();
                Assert.Equal(42, memory.AsSpan()[7]);
                var reserved = storage.ReservedCapacity;

                memory.Shrink(7);
                Assert.Equal(new byte[] { 7 }, memory.AsSpan().ToArray());
                memory.GrowZeroed(7);

                Assert.Equal(new byte[] { 7, 0, 0, 0, 0, 0, 0, 0 }, memory.AsSpan().ToArray());
                Assert.Equal(8, storage.UsedCapacity);
                Assert.Equal(reserved, storage.ReservedCapacity);
            }
            finally
            {
                if (path is not null)
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public void TypedOperationsUseElementCountsAndFollowTheBackingGrowthPolicy()
        {
            using var storage = new HeapResizableDirectMemory { GrowthStep = 7 };
            storage.ShrinkToFit();
            IRawMemory<int> memory = new RawMemory<int>(storage);
            Assert.True(memory.AsSpan().IsEmpty);
            memory.Reserve(2);
            Assert.Equal(14, storage.ReservedCapacity);
            Assert.Equal(0, memory.Length);

            memory.GrowFilled(2, 5);
            memory.Slice(1, 1)[0] = 9;
            memory.GrowWith(2, index => (int)index * 10);
            memory.GrowFrom([30, 40]);
            Assert.Equal(6, memory.Length);
            Assert.Equal(24, storage.UsedCapacity);
            Assert.Equal(28, storage.ReservedCapacity);
            Assert.Equal(new[] { 5, 9, 20, 30, 30, 40 }, memory.AsSpan().ToArray());

            memory.Truncate(long.MaxValue);
            Assert.Equal(6, memory.Length);
            memory.Truncate(3);
            memory.Resize(4, 17);
            Assert.Equal(new[] { 5, 9, 20, 17 }, memory.AsSpan().ToArray());
            memory.Resize(2, 0);
            memory.ShrinkToFit();
            Assert.Equal(new[] { 5, 9 }, memory.AsSpan().ToArray());
            Assert.Equal(8, storage.ReservedCapacity);

            memory.Clear();
            Assert.Equal(0, memory.Length);
            Assert.Equal(8, storage.ReservedCapacity);
            memory.GrowFilled(2, 6);
            Assert.Equal(new[] { 6, 6 }, memory.AsSpan().ToArray());
            memory.Clear();
            memory.ShrinkToFit();
            Assert.True(memory.Slice(0, 0).IsEmpty);
            Assert.Equal(0, storage.ReservedCapacity);
        }

        [Fact]
        public void MappedGrowthCanCopyFromItsOwnSliceAcrossRelocationAndPersistTheResult()
        {
            var path = Path.GetTempFileName();
            try
            {
                int[] original = [1, 9];
                File.WriteAllBytes(path, MemoryMarshal.AsBytes(original.AsSpan()).ToArray());
                using (var storage = new FileMappedResizableDirectMemory(path))
                {
                    storage.ShrinkToFit();
                    var oldAddress = storage.Pointer;
                    var memory = storage.AsRawMemory<int>();
                    Assert.Equal(original, memory.AsSpan().ToArray());

                    memory.GrowFrom(memory.Slice(1, 1));

                    Assert.NotEqual(oldAddress, storage.Pointer);
                    Assert.Equal(new[] { 1, 9, 9 }, memory.AsSpan().ToArray());
                }

                using var reader = new FileMappedResizableDirectMemory(path, FileAccess.Read);
                Assert.Equal(12, reader.UsedCapacity);
                Assert.Equal(new[] { 1, 9, 9 }, reader.AsReadOnlySpan<int>().ToArray());
                Assert.Throws<NotSupportedException>(() => reader.AsRawMemory<int>());
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void FailedFactoryKeepsTheOldLengthAndCanBeRetried()
        {
            using var storage = new HeapResizableDirectMemory();
            storage.ShrinkToFit();
            var memory = storage.AsRawMemory<int>();
            memory.GrowFilled(1, 5);
            var error = new InvalidOperationException("Injected factory failure.");

            var thrown = Assert.Throws<InvalidOperationException>(() => memory.GrowWith(2, index =>
            {
                Assert.Equal(1, memory.Length);
                return index == 1 ? -1 : throw error;
            }));

            Assert.Same(error, thrown);
            Assert.Equal(new[] { 5 }, memory.AsSpan().ToArray());
            Assert.True(storage.ReservedCapacity >= 12);
            memory.GrowZeroed(2);
            Assert.Equal(new[] { 5, 0, 0 }, memory.AsSpan().ToArray());
        }

        [Fact]
        public void InvalidRangesAndOverflowKeepTheLengthAndReservation()
        {
            using var storage = new HeapResizableDirectMemory();
            var memory = storage.AsRawMemory<long>();
            memory.GrowFilled(1, 5);
            var reserved = storage.ReservedCapacity;

            Assert.True(memory.Slice(1, 0).IsEmpty);
            Assert.Throws<ArgumentOutOfRangeException>("start", () => { memory.Slice(long.MaxValue, 0); });
            Assert.Throws<ArgumentOutOfRangeException>("length", () => { memory.Slice(1, 1); });
            Assert.Throws<ArgumentOutOfRangeException>("count", () => memory.GrowZeroed(-1));
            Assert.Throws<ArgumentOutOfRangeException>("count", () => memory.Shrink(2));
            Assert.Throws<ArgumentOutOfRangeException>("length", () => memory.Truncate(-1));
            Assert.Throws<CapacityOverflowException>("count", () => memory.GrowFilled(long.MaxValue, 8));
            Assert.Throws<CapacityOverflowException>("length", () => memory.Resize(long.MaxValue, 8));
            Assert.Throws<CapacityOverflowException>("additional", () => memory.Reserve(long.MaxValue / sizeof(long)));
            Assert.Equal(new long[] { 5 }, memory.AsSpan().ToArray());
            Assert.Equal(reserved, storage.ReservedCapacity);

            storage.Resize(storage.Size + 1);
            Assert.Throws<InvalidOperationException>(() => storage.AsRawMemory<long>());
            Assert.Throws<InvalidOperationException>(() => { _ = memory.Length; });
        }
    }
}
