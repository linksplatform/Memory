using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace Platform.Memory.Tests
{
    public class ResizableDirectMemoryTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReservationNotificationsReportCommittedChanges(bool useFileMapping)
        {
            using IResizableDirectMemory memory = useFileMapping
                ? new TemporaryFileMappedResizableDirectMemory()
                : new HeapResizableDirectMemory();
            var originalPointer = memory.Pointer;
            var originalCapacity = memory.ReservedCapacity;
            var pointers = new List<(IntPtr Old, IntPtr New)>();
            var capacities = new List<(long Old, long New)>();
            Action<IntPtr, IntPtr> pointerChanged = (oldPointer, newPointer) =>
            {
                Assert.Equal(memory.Pointer, newPointer);
                Assert.Equal(pointers.Count, capacities.Count);
                Assert.Equal(pointers.Count == 0 ? 0 : originalCapacity, memory.ReservedCapacity);
                pointers.Add((oldPointer, newPointer));
            };
            memory.PointerChanged += pointerChanged;
            memory.CapacityChanged += (oldCapacity, newCapacity) =>
            {
                Assert.Equal(memory.ReservedCapacity, newCapacity);
                capacities.Add((oldCapacity, newCapacity));
            };

            memory.UsedCapacity = 1;
            memory.ReservedCapacity = originalCapacity;
            Assert.Throws<ArgumentOutOfRangeException>(() => { memory.ReservedCapacity = 0; });
            memory.UsedCapacity = 0;
            Assert.Empty(pointers);
            Assert.Empty(capacities);

            memory.ReservedCapacity = 0;
            memory.ReservedCapacity = originalCapacity;
            var newPointer = memory.Pointer;
            Assert.NotEqual(IntPtr.Zero, newPointer);
            Assert.Equal(new[] { (originalPointer, IntPtr.Zero), (IntPtr.Zero, newPointer) }, pointers);
            Assert.Equal(new[] { (originalCapacity, 0L), (0L, originalCapacity) }, capacities);

            memory.PointerChanged -= pointerChanged;
            memory.ReservedCapacity = 0;
            Assert.Equal(2, pointers.Count);
            Assert.Equal((originalCapacity, 0L), capacities[2]);
        }

        [Fact]
        public void ReservationNotificationsHandleInPlaceAndFailedResizes()
        {
            using var memory = new TestResizableMemory();
            memory.PointerChanged += (_, _) => Assert.Fail("The address did not change.");
            var capacities = new List<(long Old, long New)>();
            memory.CapacityChanged += (oldCapacity, newCapacity) => capacities.Add((oldCapacity, newCapacity));

            Assert.Throws<IOException>(() => { memory.ReservedCapacity = 1; });
            Assert.Equal(0, memory.ReservedCapacity);
            Assert.Empty(capacities);

            memory.FailResize = false;
            memory.ReservedCapacity = 1;
            Assert.Equal((0L, 1L), Assert.Single(capacities));
        }

        [Fact]
        public void ReservationNotificationsReportAPointerMovedByAFailedResize()
        {
            using var memory = new TestResizableMemory { FailedResizePointer = new IntPtr(64) };
            var pointers = new List<(IntPtr Old, IntPtr New)>();
            memory.PointerChanged += (oldPointer, newPointer) =>
            {
                Assert.Equal(0, memory.ReservedCapacity);
                pointers.Add((oldPointer, newPointer));
            };
            memory.CapacityChanged += (_, _) => Assert.Fail("The resize failed.");

            Assert.Throws<IOException>(() => { memory.ReservedCapacity = 1; });
            Assert.Equal((IntPtr.Zero, new IntPtr(64)), Assert.Single(pointers));
            Assert.Equal(new IntPtr(64), memory.Pointer);
            Assert.Equal(0, memory.ReservedCapacity);

            memory.PointerChanged += (_, _) => throw new InvalidOperationException("Simulated handler failure.");
            memory.FailedResizePointer = new IntPtr(128);
            var error = Assert.Throws<AggregateException>(() => { memory.ReservedCapacity = 1; });
            Assert.IsType<IOException>(error.InnerExceptions[0]);
            Assert.IsType<InvalidOperationException>(error.InnerExceptions[1]);
            Assert.Equal((new IntPtr(64), new IntPtr(128)), pointers[1]);
            Assert.Equal(0, memory.ReservedCapacity);
            memory.ResetPointer();
        }

        private sealed class TestResizableMemory : ResizableDirectMemoryBase
        {
            public bool FailResize { get; set; } = true;
            public IntPtr FailedResizePointer { get; set; }
            protected override string ObjectName => nameof(TestResizableMemory);

            public void ResetPointer() => Pointer = IntPtr.Zero;

            protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
            {
                if (FailResize)
                {
                    if (FailedResizePointer != IntPtr.Zero)
                    {
                        Pointer = FailedResizePointer;
                    }
                    throw new IOException($"Simulated storage resize failure from {oldReservedCapacity} to {newReservedCapacity} bytes.");
                }
            }

            protected override void DisposePointer(IntPtr pointer, long usedCapacity) =>
                throw new InvalidOperationException($"Unexpected disposal of {usedCapacity} bytes at {pointer}.");
        }

        [Fact]
        public void UsedCapacityAcceptsZeroAndReservedCapacity()
        {
            using IResizableDirectMemory memory = new HeapResizableDirectMemory();
            var reserved = memory.ReservedCapacity;

            memory.UsedCapacity = reserved;
            Assert.Equal(reserved, memory.UsedCapacity);
            Assert.Equal(reserved, memory.Size);

            memory.UsedCapacity = 0;
            Assert.Equal(0, memory.UsedCapacity);
            Assert.Equal(0, memory.Size);
            Assert.Equal(reserved, memory.ReservedCapacity);
        }

        [Fact]
        public void UsedCapacityRejectsValuesOutsideTheRange()
        {
            using IResizableDirectMemory memory = new HeapResizableDirectMemory();
            var reserved = memory.ReservedCapacity;
            memory.UsedCapacity = 1;

            Assert.Throws<ArgumentOutOfRangeException>(() => { memory.UsedCapacity = -1; });
            Assert.Equal(1, memory.UsedCapacity);
            Assert.Throws<ArgumentOutOfRangeException>(() => { memory.UsedCapacity = reserved + 1; });
            Assert.Equal(1, memory.UsedCapacity);
            Assert.Equal(reserved, memory.ReservedCapacity);
        }

        [Fact]
        public void ReservedCapacityRejectsNegativeValuesWhenUnused()
        {
            using IResizableDirectMemory memory = new HeapResizableDirectMemory();
            var reserved = memory.ReservedCapacity;

            Assert.Throws<ArgumentOutOfRangeException>(() => { memory.ReservedCapacity = -1; });

            Assert.Equal(reserved, memory.ReservedCapacity);
            Assert.Equal(0, memory.UsedCapacity);
        }

        [Fact]
        public void ReservedCapacityAcceptsUsedCapacityAndRejectsSmallerValues()
        {
            using IResizableDirectMemory memory = new TemporaryFileMappedResizableDirectMemory();
            const long used = 2;
            memory.UsedCapacity = used;
            memory.ReservedCapacity = used;
            Assert.Equal(used, memory.ReservedCapacity);

            Assert.Throws<ArgumentOutOfRangeException>(() => { memory.ReservedCapacity = used - 1; });

            Assert.Equal(used, memory.ReservedCapacity);
            Assert.Equal(used, memory.UsedCapacity);

            memory.UsedCapacity = 0;
            memory.ReservedCapacity = 0;
            Assert.Equal(0, memory.ReservedCapacity);
            Assert.Throws<ArgumentOutOfRangeException>(() => { memory.UsedCapacity = 1; });
        }

        [Theory]
        [InlineData(nameof(IResizableDirectMemory.ReservedCapacity))]
        [InlineData(nameof(IResizableDirectMemory.UsedCapacity))]
        public void CapacityDocumentsTheRangeException(string property)
        {
            var doc = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Platform.Memory.xml"));
            var memberName = $"P:{typeof(IResizableDirectMemory).FullName}.{property}";
            var member = doc.Descendants("member").Single(element => (string?)element.Attribute("name") == memberName);

            Assert.Contains(member.Elements("exception"), exception =>
                (string?)exception.Attribute("cref") == "T:System.ArgumentOutOfRangeException");
        }
    }
}
