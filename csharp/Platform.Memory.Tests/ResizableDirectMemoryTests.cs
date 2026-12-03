using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace Platform.Memory.Tests
{
    public class ResizableDirectMemoryTests
    {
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
