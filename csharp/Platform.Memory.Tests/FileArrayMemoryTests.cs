using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Xunit;

namespace Platform.Memory.Tests
{
    public class FileArrayMemoryTests
    {
        [Fact]
        public void ConcurrentPushReturnsDistinctIndicesAndResizeDropsTheTail()
        {
            using var file = OpenTemporaryFile();
            file.WriteByte(42);
            using var memory = new FileArrayMemory<int>(file);
            var expected = new int[64];
            Parallel.For(0, expected.Length, i => expected[memory.Push(i + 1)] = i + 1);
            Assert.Equal(expected.Length, memory.Length);
            Assert.Equal(expected, memory.ToArray());
            memory.SetLength(1);
            memory.SetLength(3);
            memory.Sync();
            Assert.Equal(new[] { expected[0], 0, 0 }, memory.ToArray());
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.SetLength(long.MaxValue));
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.SetLength(-1));
        }

        [Fact]
        public void BulkAccessUsesTheExistingFileLayout()
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                using (var memory = new FileArrayMemory<Element>(path))
                {
                    // This struct occupies two bytes in .NET memory, including the bool.
                    memory.Write(1, [new(true, 23), new(false, 42)]);
                    memory[2] = new Element(true, 42);
                    Assert.Equal(6L, memory.Size);
                    Assert.Equal(3L, memory.Length);
                }

                Assert.Equal(new byte[] { 0, 0, 1, 23, 1, 42 }, File.ReadAllBytes(path));
                using var reopened = new FileArrayMemory<Element>(path);
                Span<Element> elements = stackalloc Element[3];
                reopened.Read(0, elements);
                Assert.Equal(new Element(false, 0), elements[0]);
                Assert.Equal(new Element(true, 23), elements[1]);
                Assert.Equal(new Element(true, 42), elements[2]);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void BulkRangesCheckBoundsBeforeTransferringElements()
        {
            using var file = OpenTemporaryFile();
            file.Write(BitConverter.GetBytes(7L));
            file.WriteByte(42);
            using var memory = new FileArrayMemory<long>(file);
            var destination = new long[] { -1, -1 };

            Assert.Equal(1L, memory.Length);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory.Read(-1, destination));
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory.Read(0, destination));
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory.Read(long.MaxValue, destination));
            Assert.Equal(new long[] { -1, -1 }, destination);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory.Read(2, Span<long>.Empty));
            memory.Read(1, Span<long>.Empty);

            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory.Write(-1, [13L]));
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory.Write(long.MaxValue, [13L]));
            Assert.Throws<ArgumentOutOfRangeException>("index", () => memory.Write(long.MaxValue / sizeof(long) - 1, [13L, 17L]));
            memory.Write(long.MaxValue, ReadOnlySpan<long>.Empty);
            Assert.Equal(9L, memory.Size);

            memory.Write(1, [13L, 17L]);
            memory.Read(1, destination);
            Assert.Equal(new long[] { 13, 17 }, destination);
            Assert.Equal(7L, memory[0]);
            Assert.Equal(3L, memory.Length);
        }

        [Fact]
        public void SuppliedStreamKeepsItsAccessModeAndIsDisposedWithTheArray()
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                File.WriteAllBytes(path, BitConverter.GetBytes(7L));
                using var file = File.OpenRead(path);
                var handle = file.SafeFileHandle;
                using (var memory = new FileArrayMemory<long>(file))
                {
                    Assert.Equal(7L, memory[0]);
                    Assert.Throws<NotSupportedException>(() => memory.Write(0, [13L]));
                }

                Assert.True(handle.IsClosed);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ConcurrentWritesAndReadsUseTheirOwnRangesWhileTheFileGrows()
        {
            const int workers = 4;
            const int rounds = 64;
            using var file = OpenTemporaryFile();
            using var memory = new FileArrayMemory<long>(file);
            var options = new ParallelOptions { MaxDegreeOfParallelism = workers };
            Parallel.For(0, workers, options, worker =>
            {
                Span<long> values = stackalloc long[2];
                for (var round = 0; round < rounds; round++)
                {
                    var index = 2L * (round * workers + worker);
                    memory.Write(index, [index + 1, index + 2]);
                    memory[index] = -index - 1;
                    memory.Read(index, values);
                    Assert.Equal(-index - 1, values[0]);
                    Assert.Equal(index + 2, values[1]);
                }
            });

            Assert.Equal(2L * rounds * workers, memory.Length);
            var all = new long[memory.Length];
            memory.Read(0, all);
            for (var index = 0; index < all.Length; index += 2)
            {
                Assert.Equal(-index - 1L, all[index]);
                Assert.Equal(index + 2L, all[index + 1]);
            }
        }

        private static FileStream OpenTemporaryFile() => new FileStream(
            Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private readonly record struct Element(bool Flag, byte Value);
    }
}
