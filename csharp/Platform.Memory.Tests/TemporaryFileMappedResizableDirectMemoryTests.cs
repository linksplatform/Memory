using System;
using System.IO;
using System.Runtime.InteropServices;
using Xunit;

#pragma warning disable CS0618 // Exercise the compatibility setters for explicit capacity changes.

namespace Platform.Memory.Tests
{
    public class TemporaryFileMappedResizableDirectMemoryTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ResizesAndDeletesItsBackingFileOnDispose(bool native)
        {
            var pageSize = Environment.SystemPageSize;
            using var memory = new TemporaryMapping(FileMappingTests.CreateMapper(native));
            var path = memory.BackingPath;
            Assert.True(File.Exists(path));
            Assert.False(memory.FlushOnDispose);
            Assert.Equal(0, memory.UsedCapacity);
            Assert.Equal(pageSize, memory.ReservedCapacity);
            memory.UsedCapacity = 1;
            Marshal.WriteByte(memory.Pointer, 42);

            memory.ReservedCapacity = 2L * pageSize;
            Assert.Equal(2L * pageSize, new FileInfo(path).Length);
            Assert.Equal(42, Marshal.ReadByte(memory.Pointer));

            Assert.Throws<CapacityBelowUsedException>(() => memory.ReservedCapacity = 0);
            Assert.Equal(2L * pageSize, memory.ReservedCapacity);
            memory.ReservedCapacity = pageSize;
            Assert.Equal(pageSize, new FileInfo(path).Length);
            Assert.Equal(42, Marshal.ReadByte(memory.Pointer));

            memory.Dispose();
            Assert.False(File.Exists(path));
            Assert.Throws<ObjectDisposedException>(() => memory.Pointer);
        }

        private sealed class TemporaryMapping(IMapper mapper) : TemporaryFileMappedResizableDirectMemory(mapper, 1)
        {
            public string BackingPath => Path;
        }
    }
}
