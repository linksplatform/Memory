using System;
using Xunit;

namespace Platform.Memory.Tests
{
    public class FunctionArrayMemoryTests
    {
        [Fact]
        public void ReadsAreLazyAndNeverCached()
        {
            long calls = 0;
            var view = new FunctionArrayMemory<long>(long.MaxValue / sizeof(long), i => i + ++calls);
            IArrayMemory<long> memory = view;
            Assert.False(view.CanWrite);
            Assert.Equal(long.MaxValue - 7, memory.Size);
            long last = memory.Length - 1;
            Assert.Equal(last + 1, memory[last]);
            Assert.Equal(last + 2, memory[last]);
            Assert.Throws<NotSupportedException>(() => memory[0] = 1);
        }

        [Fact]
        public void WriterControlsRetentionAndBoundsAreCheckedFirst()
        {
            int writes = 0;
            var view = new FunctionArrayMemory<long>(3, i => i, (i, value) =>
            {
                Assert.Equal(2L, i);
                Assert.Equal(1L, value);
                writes++;
            });
            Assert.True(view.CanWrite);
            IArrayMemory<long> memory = view;
            memory[2] = memory[1];
            Assert.Equal(2L, memory[2]);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory[-1]);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory[3] = 0);
            Assert.Equal(1, writes);
        }

        [Fact]
        public void RejectsInvalidViewsAndEmptyAccess()
        {
            Assert.Throws<ArgumentNullException>("read", () => new FunctionArrayMemory<byte>(1, null!));
            Assert.Throws<ArgumentOutOfRangeException>("length", () => new FunctionArrayMemory<byte>(-1, _ => 0));
            Assert.Throws<ArgumentOutOfRangeException>("length", () => new FunctionArrayMemory<long>(long.MaxValue, i => i));
            var empty = new FunctionArrayMemory<byte>(0, _ => throw new InvalidOperationException());
            Assert.Throws<ArgumentOutOfRangeException>("index", () => empty[0]);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => empty[0] = 0);
        }
    }
}
