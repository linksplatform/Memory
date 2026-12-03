using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Xunit;

namespace Platform.Memory.Tests
{
    public class ResizableDirectMemoryTests
    {
        private sealed class CapacityOnlyMemory : ResizableDirectMemoryBase
        {
            public (long OldCapacity, long NewCapacity) LastResize { get; private set; }
            protected override string ObjectName => nameof(CapacityOnlyMemory);
            protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
                => LastResize = (oldReservedCapacity, newReservedCapacity);

            protected override void DisposePointer(IntPtr pointer, long usedCapacity)
                => throw new InvalidOperationException($"Capacity-only memory unexpectedly owned {usedCapacity} bytes at {pointer}.");
        }

        [Fact]
        public void ReserveUsesSpareCapacityAndDefaultsToExactGrowth()
        {
            using var memory = new CapacityOnlyMemory { ReservedCapacity = 9, UsedCapacity = 3 };
            Assert.Equal(1, memory.GrowthStep);

            memory.Reserve(0);
            memory.Reserve(6);
            Assert.Equal(9, memory.ReservedCapacity);
            Assert.Equal((0L, 9L), memory.LastResize);

            memory.Reserve(7);
            Assert.Equal(10, memory.ReservedCapacity);
            Assert.Equal(3, memory.UsedCapacity);
            Assert.Equal((9L, 10L), memory.LastResize);
        }

        [Theory]
        [InlineData("heap")]
        [InlineData("mapped")]
        [InlineData("temporary")]
        public void GrowthStepRoundsGrowthFromTheCurrentReservation(string storage)
        {
            var path = storage == "mapped" ? Path.GetTempFileName() : null;
            try
            {
                using (ResizableDirectMemoryBase memory = storage switch
                {
                    "heap" => new HeapResizableDirectMemory(),
                    "mapped" => new FileMappedResizableDirectMemory(path!),
                    "temporary" => new TemporaryFileMappedResizableDirectMemory(),
                    _ => throw new ArgumentOutOfRangeException(nameof(storage))
                })
                {
                    var initial = memory.ReservedCapacity;
                    memory.GrowthStep = 4;
                    Assert.Equal(initial, memory.ReservedCapacity);
                    memory.UsedCapacity = 3;
                    memory.ReservedCapacity = 9;
                    Assert.Equal(9, memory.ReservedCapacity);
                    Marshal.WriteByte(memory.Pointer, 2, 42);

                    IResizableDirectMemory resizable = memory;
                    resizable.Reserve(15);
                    Assert.Equal(21, memory.ReservedCapacity);
                    memory.ReservedCapacity = 25;
                    Assert.Equal(25, memory.ReservedCapacity);
                    memory.ReservedCapacity = 26;
                    Assert.Equal(29, memory.ReservedCapacity);
                    Assert.Equal(3, memory.UsedCapacity);
                    Assert.Equal(42, Marshal.ReadByte(memory.Pointer, 2));
                    if (path is not null)
                    {
                        Assert.Equal(29, new FileInfo(path).Length);
                    }
                }

                if (path is not null)
                {
                    Assert.Equal(new byte[] { 0, 0, 42 }, File.ReadAllBytes(path));
                }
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
        public void InvalidGrowthRequestsDoNotResize()
        {
            using var memory = new CapacityOnlyMemory { ReservedCapacity = 9, UsedCapacity = 3, GrowthStep = long.MaxValue };

            Assert.Throws<ArgumentOutOfRangeException>(() => memory.GrowthStep = 0);
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.GrowthStep = -1);
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Reserve(-1));
            Assert.Throws<OverflowException>(() => memory.Reserve(long.MaxValue));
            Assert.Throws<OverflowException>(() => memory.Reserve(7));

            Assert.Equal(long.MaxValue, memory.GrowthStep);
            Assert.Equal(9, memory.ReservedCapacity);
            Assert.Equal(3, memory.UsedCapacity);
            Assert.Equal((0L, 9L), memory.LastResize);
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
