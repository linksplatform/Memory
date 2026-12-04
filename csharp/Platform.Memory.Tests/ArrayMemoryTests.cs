using System;
using System.IO;
using Xunit;

namespace Platform.Memory.Tests
{
    public class ArrayMemoryTests
    {
        [Fact]
        public void ManagedArrayReportsSizeInBytes()
        {
            IMemory memory = new ArrayMemory<long>(3);
            Assert.Equal(24L, memory.Size);

            IMemory references = new ArrayMemory<object>(3);
            Assert.Equal(3L * IntPtr.Size, references.Size);
        }

        [Fact]
        public void FileReadBeyondEndThrows()
        {
            using var stream = OpenTemporaryFile();
            using var memory = new FileArrayMemory<long>(stream);
            memory[2] = 7;

            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory[100]);
        }

        [Fact]
        public void FileIndexerDoesNotSeekSuppliedStream()
        {
            using var stream = new SeekTrackingFileStream();
            using var memory = new FileArrayMemory<long>(stream);

            memory[2] = 7;
            memory[0] = 13;

            Assert.Equal(7L, memory[2]);
            Assert.Equal(13L, memory[0]);
            Assert.Equal(0, stream.SeekCount);
        }

        [Fact]
        public void ManagedArrayUsesElementLengthAndChecksReads()
        {
            AssertArrayContract(new ArrayMemory<long>(3));
            AssertEmpty(new ArrayMemory<long>(0));
        }

        [Fact]
        public void FileArrayUsesElementLengthAndChecksReads()
        {
            using var stream = OpenTemporaryFile();
            using var memory = new FileArrayMemory<long>(stream);
            AssertEmpty(memory);

            memory[2] = 7;
            Assert.Equal(0L, memory[0]);
            Assert.Equal(7L, memory[2]);
            AssertArrayContract(memory);
        }

        [Fact]
        public void FileArrayCountsOnlyCompleteElements()
        {
            using var stream = OpenTemporaryFile();
            stream.Write(BitConverter.GetBytes(7L));
            stream.WriteByte(42);
            using var memory = new FileArrayMemory<long>(stream);

            Assert.Equal(9L, memory.Size);
            Assert.Equal(1L, memory.Length);
            Assert.Equal(7L, memory[0]);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory[1]);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory[1L << 61] = 0L);
            Assert.Equal(7L, memory[0]);

            memory[1] = 13;
            Assert.Equal(16L, memory.Size);
            Assert.Equal(2L, memory.Length);
            Assert.Equal(13L, memory[1]);
        }

        [Fact]
        public void DirectMemoryAdapterUsesCurrentElementLengthAndChecksReads()
        {
            var heapMemory = new HeapResizableDirectMemory();
            using var memory = new DirectMemoryAsArrayMemoryAdapter<long>(heapMemory);
            AssertEmpty(memory);

            heapMemory.UsedCapacity = 24;
            AssertArrayContract(memory);

            heapMemory.UsedCapacity = 17;
            Assert.Equal(17L, memory.Size);
            Assert.Equal(2L, memory.Length);
            Assert.Equal(11L, memory[1]);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory[2]);
        }

        [Fact]
        public void DirectMemoryAdapterOwnsItsBackingMemory()
        {
            using var heap = new HeapResizableDirectMemory();
            using (var memory = new DirectMemoryAsArrayMemoryAdapter<long>(heap))
            {
                heap.UsedCapacity = sizeof(long);
                memory[0] = 42;
                Assert.Equal(42L, memory[0]);
            }

            Assert.Throws<ObjectDisposedException>(() => heap.Pointer);
        }

        private static void AssertArrayContract(IArrayMemory<long> memory)
        {
            Assert.Equal(24L, memory.Size);
            Assert.Equal(3L, memory.Length);
            for (long index = 0; index < memory.Length; index++)
            {
                memory[index] = index + 10;
                Assert.Equal(index + 10, memory[index]);
            }

            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory[-1]);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory[memory.Length]);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory[long.MaxValue]);
        }

        private static void AssertEmpty(IArrayMemory<long> memory)
        {
            Assert.Equal(0L, memory.Size);
            Assert.Equal(0L, memory.Length);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory[0]);
        }

        private static FileStream OpenTemporaryFile() => new FileStream(
            Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);

        private sealed class SeekTrackingFileStream() : FileStream(
            Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose)
        {
            public int SeekCount { get; private set; }

            public override long Seek(long offset, SeekOrigin origin)
            {
                SeekCount++;
                return base.Seek(offset, origin);
            }
        }
    }
}
