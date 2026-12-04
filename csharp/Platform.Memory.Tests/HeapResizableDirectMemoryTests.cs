using System;
using Xunit;

namespace Platform.Memory.Tests
{
    public unsafe class HeapResizableDirectMemoryTests
    {
        [Fact]
        public void CorrectMemoryReallocationTest()
        {
            using var heapMemory = new HeapResizableDirectMemory();
            var value1 = GetLastByte(heapMemory);
            heapMemory.ReservedCapacity *= 2;
            var value2 = GetLastByte(heapMemory);
            Assert.Equal(value1, value2);
            Assert.Equal(0, value1);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CanInitializeAndUseNewBytesWithEitherSetting(bool zeroInitialize)
        {
            using var memory = new HeapResizableDirectMemory(1, zeroInitialize);
            Assert.Equal(HeapResizableDirectMemory.MinimumCapacity, memory.ReservedCapacity);
            var capacity = checked((int)memory.ReservedCapacity);
            var bytes = new Span<byte>((void*)memory.Pointer, capacity);
            if (zeroInitialize)
            {
                Assert.Equal(-1, bytes.IndexOfAnyExcept((byte)0));
            }
            bytes.Fill(0x5a);
            memory.UsedCapacity = capacity;

            const int growthStep = 7;
            memory.GrowthStep = growthStep;
            memory.ReservedCapacity = capacity + 1;

            Assert.Equal(capacity + growthStep, memory.ReservedCapacity);
            Assert.Equal(capacity, memory.UsedCapacity);
            bytes = new Span<byte>((void*)memory.Pointer, capacity + growthStep);
            Assert.Equal(-1, bytes[..capacity].IndexOfAnyExcept((byte)0x5a));
            if (zeroInitialize)
            {
                Assert.Equal(-1, bytes[capacity..].IndexOfAnyExcept((byte)0));
            }
            bytes[capacity..].Fill(0x7f);
            memory.UsedCapacity = memory.ReservedCapacity;
            Assert.Equal(0x7f, bytes[capacity]);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1024)]
        public void ShrinkPreservesRetainedBytes(long usedCapacity)
        {
            using var memory = new HeapResizableDirectMemory(4096);
            memory.UsedCapacity = usedCapacity;
            new Span<byte>((void*)memory.Pointer, 1024).Fill(0x5a);

            memory.ReservedCapacity = 1024;

            Assert.Equal(1024, memory.ReservedCapacity);
            Assert.Equal(usedCapacity, memory.UsedCapacity);
            Assert.Equal(-1, new ReadOnlySpan<byte>((void*)memory.Pointer, 1024).IndexOfAnyExcept((byte)0x5a));
        }

        [Fact]
        public void GrowthClearsOnlyNewBytes()
        {
            using var memory = new HeapResizableDirectMemory(4096);
            var originalCapacity = checked((int)memory.ReservedCapacity);
            memory.UsedCapacity = 1;
            new Span<byte>((void*)memory.Pointer, originalCapacity).Fill(0x5a);

            memory.ReservedCapacity = originalCapacity * 2;

            Assert.Equal(originalCapacity * 2, memory.ReservedCapacity);
            Assert.Equal(1, memory.UsedCapacity);
            var pointer = (byte*)memory.Pointer;
            Assert.Equal(-1, new ReadOnlySpan<byte>(pointer, originalCapacity).IndexOfAnyExcept((byte)0x5a));
            Assert.Equal(-1, new ReadOnlySpan<byte>(pointer + originalCapacity, originalCapacity).IndexOfAnyExcept((byte)0));
        }

        [Fact]
        public void EqualCapacityKeepsPointerAndContents()
        {
            using var memory = new HeapResizableDirectMemory(4096);
            var originalCapacity = memory.ReservedCapacity;
            var pointer = memory.Pointer;
            memory.UsedCapacity = 1;
            *(byte*)pointer = 0x5a;

            memory.ReservedCapacity = originalCapacity;

            Assert.Equal(pointer, memory.Pointer);
            Assert.Equal(originalCapacity, memory.ReservedCapacity);
            Assert.Equal(1, memory.UsedCapacity);
            Assert.Equal(0x5a, *(byte*)memory.Pointer);
        }

        [Fact]
        public void ShrinkBelowUsedCapacityKeepsOriginalAllocation()
        {
            using var memory = new HeapResizableDirectMemory(4096);
            var originalCapacity = memory.ReservedCapacity;
            var pointer = memory.Pointer;
            memory.UsedCapacity = 1025;
            ((byte*)pointer)[1024] = 0x5a;

            Assert.Throws<ArgumentOutOfRangeException>(() => { memory.ReservedCapacity = 1024; });

            Assert.Equal(pointer, memory.Pointer);
            Assert.Equal(originalCapacity, memory.ReservedCapacity);
            Assert.Equal(1025, memory.UsedCapacity);
            Assert.Equal(0x5a, ((byte*)memory.Pointer)[1024]);
        }

        [Fact]
        public void ZeroReservationCanGrowAgain()
        {
            using var memory = new HeapResizableDirectMemory(4096);
            *(byte*)memory.Pointer = 0x5a;

            memory.ReservedCapacity = 0;

            Assert.Equal(IntPtr.Zero, memory.Pointer);
            Assert.Equal(0, memory.ReservedCapacity);
            Assert.Equal(0, memory.UsedCapacity);

            memory.ReservedCapacity = 1024;

            Assert.Equal(1024, memory.ReservedCapacity);
            Assert.Equal(-1, new ReadOnlySpan<byte>((void*)memory.Pointer, 1024).IndexOfAnyExcept((byte)0));
        }

        private static byte GetLastByte(HeapResizableDirectMemory heapMemory)
        {
            var pointer1 = (void*)heapMemory.Pointer;
            return *((byte*)pointer1 + heapMemory.ReservedCapacity - 1);
        }
    }
}
