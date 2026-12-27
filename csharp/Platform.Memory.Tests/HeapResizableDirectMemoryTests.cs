using System;
using System.Runtime.InteropServices;
using Xunit;

#pragma warning disable CS0618 // Exercise the compatibility setters for explicit capacity changes.

namespace Platform.Memory.Tests
{
    public unsafe class HeapResizableDirectMemoryTests
    {
        private sealed class CountingAllocator : IHeapAllocator
        {
            public int LiveBlocks { get; private set; }
            public bool Reject { get; set; }

            public bool Undersized { get; set; }

            public (IntPtr Address, nuint ByteCount) Allocate(nuint byteCount, nuint alignment)
            {
                if (Reject) { return (IntPtr.Zero, 0); }
                if (Undersized) { byteCount /= 2; }
                var block = NativeMemory.AlignedAlloc(byteCount, alignment);
                LiveBlocks++;
                NativeMemory.Fill(block, byteCount, 42);
                return ((IntPtr)block, byteCount);
            }

            public void Free(IntPtr address)
            {
                NativeMemory.AlignedFree((void*)address);
                LiveBlocks--;
            }
        }

        [Fact]
        public void CustomAllocatorRetainsOwnershipAndRollsBackFailedGrowth()
        {
            var allocator = new CountingAllocator();
            using (var storage = new HeapResizableDirectMemory(1, true, 64, allocator))
            {
                var values = new RawMemory<int>(storage);
                values.GrowFilled(1, 17);
                values.SetCapacity(16);
                Assert.Equal(1, allocator.LiveBlocks);
                allocator.Undersized = true;
                Assert.Throws<AllocationException>(() => values.SetCapacity(32));
                Assert.Equal(1, allocator.LiveBlocks);
                Assert.Equal(16, values.Capacity);
                Assert.Equal(17, values.AsSpan()[0]);
                allocator.Undersized = false;
                values.SetCapacity(32);
                storage.Resize(32 * sizeof(int));
                Assert.Equal(0, values.AsSpan()[31]);
                allocator.Reject = true;
                Assert.Throws<AllocationException>(() => values.SetCapacity(64));
                Assert.Equal(32, values.Capacity);
                Assert.Equal(17, values.AsSpan()[0]);
            }
            Assert.Equal(0, allocator.LiveBlocks);
        }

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
        [InlineData(true, 0)]
        [InlineData(false, 0)]
        [InlineData(true, 64)]
        [InlineData(false, 64)]
        public void CanInitializeAndUseNewBytesWithEitherSetting(bool zeroInitialize, int alignment)
        {
            using var memory = alignment == 0
                ? new HeapResizableDirectMemory(1, zeroInitialize)
                : new HeapResizableDirectMemory(1, zeroInitialize, (nuint)alignment);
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
            if (alignment != 0)
            {
                AssertAligned(memory.Pointer, (nuint)alignment);
            }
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

            Assert.Throws<CapacityBelowUsedException>(() => { memory.ReservedCapacity = 1024; });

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

        [Fact]
        public void AlignedReservationRetainsAlignmentAcrossTheAllocationLifetime()
        {
            const int alignment = 64;
            const int retainedCapacity = alignment + 3;
            const int regrownCapacity = retainedCapacity + 2;
            using var memory = new HeapResizableDirectMemory(
                HeapResizableDirectMemory.MinimumCapacity + 3, zeroInitialize: true, alignment: alignment);
            AssertAligned(memory.Pointer, alignment);
            new Span<byte>((void*)memory.Pointer, checked((int)memory.ReservedCapacity)).Fill(0x5a);
            memory.UsedCapacity = retainedCapacity;

            memory.ReservedCapacity = retainedCapacity;
            AssertAligned(memory.Pointer, alignment);
            Assert.Equal(retainedCapacity, memory.ReservedCapacity);

            // Regrow into bytes that can still fit in the allocator's alignment padding.
            memory.ReservedCapacity = regrownCapacity;
            AssertAligned(memory.Pointer, alignment);
            Assert.Equal(regrownCapacity, memory.ReservedCapacity);
            Assert.Equal(retainedCapacity, memory.UsedCapacity);
            var bytes = new ReadOnlySpan<byte>((void*)memory.Pointer, regrownCapacity);
            Assert.Equal(-1, bytes[..retainedCapacity].IndexOfAnyExcept((byte)0x5a));
            Assert.Equal(-1, bytes[retainedCapacity..].IndexOfAnyExcept((byte)0));

            memory.UsedCapacity = 0;
            memory.ReservedCapacity = 0;
            Assert.Equal(IntPtr.Zero, memory.Pointer);

            memory.ReservedCapacity = regrownCapacity;
            AssertAligned(memory.Pointer, alignment);
            Assert.Equal(-1, new ReadOnlySpan<byte>((void*)memory.Pointer, regrownCapacity).IndexOfAnyExcept((byte)0));
        }

        [Fact]
        public void RejectsAlignmentThatIsNotAPowerOfTwo()
        {
            Assert.Throws<ArgumentOutOfRangeException>("alignment", () =>
                new HeapResizableDirectMemory(4096, zeroInitialize: true, alignment: 48));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(64)]
        public void FailedGrowthKeepsPointerCapacityContentsAndEvents(int alignment)
        {
            using var memory = new HeapResizableDirectMemory(4096, zeroInitialize: true, alignment: (nuint)alignment);
            var pointer = memory.Pointer;
            var capacity = memory.ReservedCapacity;
            memory.UsedCapacity = 1;
            new Span<byte>((void*)pointer, checked((int)capacity)).Fill(0x5a);
            var pointerChanges = 0;
            var capacityChanges = 0;
            memory.PointerChanged += (_, _) => pointerChanges++;
            memory.CapacityChanged += (_, _) => capacityChanges++;

            // An unaddressable request fails before any pages can be committed.
            if (IntPtr.Size == 8)
            {
                var error = Assert.Throws<AllocationException>(() => { memory.ReservedCapacity = long.MaxValue / 2; });
                Assert.IsType<OutOfMemoryException>(error.InnerException);
            }
            else
            {
                Assert.Throws<CapacityOverflowException>(() => { memory.ReservedCapacity = long.MaxValue / 2; });
            }

            Assert.Equal(pointer, memory.Pointer);
            Assert.Equal(capacity, memory.ReservedCapacity);
            Assert.Equal(1, memory.UsedCapacity);
            Assert.Equal(-1, new ReadOnlySpan<byte>((void*)memory.Pointer, checked((int)capacity)).IndexOfAnyExcept((byte)0x5a));
            Assert.Equal(0, pointerChanges);
            Assert.Equal(0, capacityChanges);

            memory.ReservedCapacity = capacity + 1;
            Assert.Equal(1, capacityChanges);
            Assert.Equal(0, ((byte*)memory.Pointer)[capacity]);
        }

        private static void AssertAligned(IntPtr pointer, nuint alignment)
        {
            Assert.NotEqual(IntPtr.Zero, pointer);
            Assert.Equal((nuint)0, (nuint)pointer % alignment);
        }

        private static byte GetLastByte(HeapResizableDirectMemory heapMemory)
        {
            var pointer1 = (void*)heapMemory.Pointer;
            return *((byte*)pointer1 + heapMemory.ReservedCapacity - 1);
        }
    }
}
