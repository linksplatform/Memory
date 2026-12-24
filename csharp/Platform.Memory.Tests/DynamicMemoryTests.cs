using System;
using System.IO;
using Xunit;

namespace Platform.Memory.Tests
{
    public class DynamicMemoryTests
    {
        [Fact]
        public unsafe void ReleasesOnlyEmptyPagesAndReusesAddresses()
        {
            var page = Environment.SystemPageSize;
            using var memory = new DynamicMemory(page + 1);
            nint first = 0;
            memory.Access(page - 1, 2, bytes =>
            {
                fixed (byte* address = bytes)
                {
                    first = (nint)address;
                    *address = 1;
                }
                ref var last = ref bytes[1];
                last = 2;
                Assert.Throws<InvalidOperationException>(() => memory.Access(0, 1, _ => { }));
            });
            memory.Access(page, 1, bytes => bytes.Clear());
            memory.Access(page - 1, 2, bytes =>
            {
                fixed (byte* address = bytes)
                {
                    Assert.Equal(first, (nint)address);
                    Assert.Equal(1, address[0]);
                    Assert.Equal(0, address[1]);
                }
            });
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Access(page, 2, _ => { }));
        }

        [Fact]
        public unsafe void DisposalDefersReleaseUntilTheCallbackFinishes()
        {
            using var memory = new DynamicMemory(1);
            memory.Access(0, 1, bytes =>
            {
                fixed (byte* address = bytes)
                {
                    memory.Dispose();
                    Assert.Throws<ObjectDisposedException>(() => memory.Access(0, 1, _ => { }));
                    System.Threading.Volatile.Write(ref *address, (byte)42);
                    Assert.Equal(42, System.Threading.Volatile.Read(ref *address));
                }
            });
            Assert.Throws<ObjectDisposedException>(() => memory.Access(0, 1, _ => { }));
        }

        [Fact]
        public void ClearingLastValueTruncatesImportedPadding()
        {
            var path = Path.GetTempFileName();
            try
            {
                File.WriteAllBytes(path, [1, 0, 1, 0, 0]);
                using var memory = new DynamicMemory(5, path);
                memory.Access(0, 1, bytes => bytes.Clear());
                memory.Access(2, 1, bytes =>
                {
                    Assert.Equal(1, bytes[0]);
                    bytes.Clear();
                });
                Assert.Equal(0, new FileInfo(path).Length);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void FileGrowsPersistsAndTruncatesAcrossZeroGaps()
        {
            var last = 3 * Environment.SystemPageSize;
            var path = Path.GetTempFileName();
            try
            {
                using (var memory = new DynamicMemory(last + 1, path))
                {
                    memory.Access(last, 1, bytes => Assert.Equal(0, bytes[0]));
                    Assert.Equal(0, new FileInfo(path).Length);
                    memory.Access(1, 1, bytes => bytes[0] = 1);
                    memory.Access(last, 1, bytes => bytes[0] = 42);
                    Assert.Equal(last + 1, new FileInfo(path).Length);
                }
                using var reopened = new DynamicMemory(last + 1, path);
                Assert.Throws<InvalidOperationException>(() => reopened.Access(last, 1, bytes =>
                {
                    bytes.Clear();
                    throw new InvalidOperationException();
                }));
                reopened.Access(last - 1, 2, bytes =>
                {
                    Assert.Equal(0, bytes[0]);
                    Assert.Equal(42, bytes[1]);
                    bytes.Clear();
                });
                Assert.Equal(2, new FileInfo(path).Length);
                reopened.Access(1, 1, bytes =>
                {
                    Assert.Equal(1, bytes[0]);
                    bytes.Clear();
                });
                Assert.Equal(0, new FileInfo(path).Length);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
