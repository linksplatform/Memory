using System;
using System.IO;
using System.Runtime.InteropServices;
using Xunit;

namespace Platform.Memory.Tests
{
    public sealed unsafe class VirtualResizableDirectMemoryTests
    {
        private static readonly long Page = Environment.SystemPageSize;

        [Fact]
        public void MapsLazilyAndRoundsAccessibleCapacityToPages()
        {
            using var memory = new VirtualResizableDirectMemory();
            Assert.Equal(IntPtr.Zero, memory.Pointer);
            Assert.Equal(0, memory.ReservedCapacity);

            memory.Reserve(Page + 1);
            Assert.NotEqual(IntPtr.Zero, memory.Pointer);
            Assert.Equal(0, memory.Size);
            Assert.Equal(2 * Page, memory.ReservedCapacity);
            Assert.Equal(0, (long)memory.Pointer % Page);
            Assert.Equal(0, ((byte*)memory.Pointer)[2 * Page - 1]);

            using var initial = new VirtualResizableDirectMemory(1);
            Assert.Equal(Page, initial.ReservedCapacity);
            Assert.Equal(0, initial.Size);
        }

        [Fact]
        public void CommitsAndReleasesPagesInPlaceAndZeroesRecommittedPages()
        {
            using var memory = new VirtualResizableDirectMemory(1, 8 * Page);
            var address = memory.Pointer;
            var bytes = (byte*)address;
            var changes = new System.Collections.Generic.List<long>();
            memory.CapacityChanged += (_, capacity) => changes.Add(capacity);
            memory.PointerChanged += (_, _) => Assert.Fail("Growth and partial shrink should stay in place.");

            memory.Resize(1);
            bytes[0] = 77;
            memory.Resize(2 * Page + 1);
            Assert.Equal(3 * Page, memory.ReservedCapacity);
            Assert.Equal(address, memory.Pointer);
            Assert.Equal(77, bytes[0]);
            Assert.Equal(0, bytes[2 * Page]);
            bytes[2 * Page] = 99;

            memory.Resize(1);
            Assert.Equal(3 * Page, memory.ReservedCapacity);
            memory.ShrinkToFit();
            memory.ShrinkToFit();
            Assert.Equal(Page, memory.ReservedCapacity);
            Assert.Equal(address, memory.Pointer);
            memory.Resize(2 * Page + 1);

            Assert.Equal(address, memory.Pointer);
            Assert.Equal(77, bytes[0]);
            Assert.Equal(0, bytes[2 * Page]);
            Assert.Equal(new[] { 3 * Page, Page, 3 * Page }, changes);
        }

        [Fact]
        public void DoublesOnGrowthAndUnmapsAtZeroThroughTheInterface()
        {
            using var backing = new VirtualResizableDirectMemory(3 * Page);
            IResizableDirectMemory memory = backing;
            var address = memory.Pointer;
            memory.Resize(3 * Page + 1);
            Assert.Equal(6 * Page, memory.ReservedCapacity);
            Assert.Equal(address, memory.Pointer);

            memory.Resize(0);
            memory.ShrinkToFit();
            Assert.Equal(IntPtr.Zero, memory.Pointer);
            Assert.Equal(0, memory.ReservedCapacity);
            memory.Resize(1);
            Assert.Equal(0, *(byte*)memory.Pointer);
        }

        [Fact]
        public void FixedAddressRangeRejectsOversizeGrowthBeforeChangingState()
        {
            using var memory = new VirtualResizableDirectMemory(1, 3 * Page);
            var address = memory.Pointer;
            memory.Resize(1);
            *(byte*)address = 42;

            Assert.Throws<CapacityOverflowException>(() => memory.Resize(3 * Page + 1));
            Assert.Throws<CapacityOverflowException>(() => memory.Resize(long.MaxValue));
            Assert.Equal(address, memory.Pointer);
            Assert.Equal(Page, memory.ReservedCapacity);
            Assert.Equal(1, memory.Size);
            Assert.Equal(42, *(byte*)memory.Pointer);

            memory.Resize(3 * Page);
            Assert.Equal(address, memory.Pointer);
            Assert.Equal(42, *(byte*)memory.Pointer);
        }

        [Fact]
        public void AutomaticAddressRangeRelocatesAndReportsTheNewAddress()
        {
            using var memory = new VirtualResizableDirectMemory(1);
            memory.Resize(1);
            var oldAddress = memory.Pointer;
            *(byte*)oldAddress = 42;
            const long size = 64 * 1024 * 1024 + 1;
            var changes = 0;
            memory.PointerChanged += (before, after) =>
            {
                Assert.Equal(oldAddress, before);
                Assert.Equal(memory.Pointer, after);
                Assert.Equal(size, memory.Size);
                changes++;
            };

            memory.Resize(size);

            Assert.NotEqual(oldAddress, memory.Pointer);
            Assert.Equal(1, changes);
            Assert.Equal(42, *(byte*)memory.Pointer);
            Assert.Equal(0, ((byte*)memory.Pointer)[size - 1]);
        }

        [Fact]
        public void MapperFailurePreservesTheReservationAndAllowsRetry()
        {
            var mapper = new TrackingMapper();
            using var memory = new VirtualResizableDirectMemory(1, 4 * Page, mapper);
            memory.Resize(1);
            var address = memory.Pointer;
            *(byte*)address = 123;
            mapper.FailCommit = true;

            var error = Assert.Throws<AllocationException>(() => memory.Resize(Page + 1));
            Assert.IsType<IOException>(error.InnerException);
            Assert.Equal(address, memory.Pointer);
            Assert.Equal(Page, memory.ReservedCapacity);
            Assert.Equal(1, memory.Size);
            Assert.Equal(123, *(byte*)memory.Pointer);

            mapper.FailCommit = false;
            memory.Resize(Page + 1);
            Assert.Equal(address, memory.Pointer);
            Assert.Equal(1, mapper.Reservations);
            memory.Resize(0);
            memory.ShrinkToFit();
            Assert.Equal(1, mapper.Releases);
            memory.Dispose();
            Assert.Equal(1, mapper.Releases);
        }

        [Fact]
        public void TypedGrowthAndFixedVirtualArraysUseAnonymousStorage()
        {
            using var memory = new VirtualResizableDirectMemory();
            var typed = memory.AsRawMemory<uint>();
            typed.GrowFilled(Page / sizeof(uint) + 1, 123);
            typed.Shrink(1);
            typed.GrowZeroed(1);
            Assert.Equal(123u, typed.AsSpan()[0]);
            Assert.Equal(0u, typed.AsSpan()[^1]);

            using var array = new VirtualArrayMemory<uint>(Page / sizeof(uint) + 1);
            Assert.Equal(Page + sizeof(uint), array.Size);
            Assert.Equal(0u, array[0]);
            array[array.Length - 1] = 456;
            Assert.Equal(456u, array.AsSpan()[^1]);
            Assert.Throws<ArgumentOutOfRangeException>(() => array[-1]);
            Assert.Throws<ArgumentOutOfRangeException>(() => array[array.Length] = 7);
            Assert.Throws<CapacityOverflowException>(() => new VirtualArrayMemory<uint>(long.MaxValue));

            using var empty = new VirtualArrayMemory<uint>(0);
            Assert.True(empty.AsSpan().IsEmpty);
        }

        [Fact]
        public void VirtualArrayCanGrowWithinItsFixedElementCapacity()
        {
            using var array = new VirtualArrayMemory<uint>(3, 0);
            Assert.Equal(0, array.Length);
            Assert.Equal(3, array.Capacity);
            array.Resize(3, 7);
            Assert.Equal(new uint[] { 7, 7, 7 }, array.AsSpan().ToArray());
            array.Resize(1);
            Assert.Throws<ArgumentOutOfRangeException>(() => array[1]);
            array.Resize(2);
            Assert.Equal(new uint[] { 7, 0 }, array.AsSpan().ToArray());
            Assert.Throws<ArgumentOutOfRangeException>(() => array.Resize(4));
            Assert.Equal(2, array.Length);
        }

        private sealed class TrackingMapper : IVirtualMemoryMapper
        {
            internal bool FailCommit { get; set; }
            internal int Reservations { get; private set; }
            internal int Releases { get; private set; }

            public VirtualMemoryReservation ReserveAddressSpace(long capacity)
            {
                Reservations++;
                return new Reservation(this, capacity);
            }

            private sealed class Reservation : VirtualMemoryReservation
            {
                private readonly TrackingMapper _mapper;

                internal Reservation(TrackingMapper mapper, long capacity)
                {
                    _mapper = mapper;
                    var address = NativeMemory.AlignedAlloc((nuint)capacity, (nuint)Page);
                    if (address == null)
                    {
                        throw new OutOfMemoryException();
                    }
                    SetHandle((nint)address);
                }

                protected override void Commit(long offset, long length)
                {
                    if (_mapper.FailCommit)
                    {
                        throw new IOException("Simulated commit failure.");
                    }
                    NativeMemory.Clear((byte*)handle + offset, (nuint)length);
                }

                protected override void Decommit(long offset, long length) { }

                protected override bool ReleaseHandle()
                {
                    NativeMemory.AlignedFree((void*)handle);
                    _mapper.Releases++;
                    return true;
                }
            }
        }
    }
}
