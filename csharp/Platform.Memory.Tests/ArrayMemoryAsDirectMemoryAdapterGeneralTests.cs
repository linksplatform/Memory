using System;
using Xunit;

namespace Platform.Memory.Tests
{
    public unsafe class ArrayMemoryAsDirectMemoryAdapterGeneralTests
    {
        [Fact]
        public void BasicFunctionalityWithArrayMemoryTest()
        {
            var arrayMemory = new ArrayMemory<int>(10);
            arrayMemory[0] = 42;
            arrayMemory[9] = 84;

            using var adapter = new ArrayMemoryAsDirectMemoryAdapterGeneral<int>(arrayMemory);

            Assert.Equal(10 * sizeof(int), adapter.Size);
            Assert.NotEqual(IntPtr.Zero, adapter.Pointer);

            var pointer = (int*)adapter.Pointer;
            Assert.Equal(42, pointer[0]);
            Assert.Equal(84, pointer[9]);
        }

        [Fact]
        public void ReadOnlyModeTest()
        {
            var arrayMemory = new ArrayMemory<int>(5);
            arrayMemory[0] = 100;

            var adapter = new ArrayMemoryAsDirectMemoryAdapterGeneral<int>(arrayMemory, isReadOnly: true);

            var pointer = (int*)adapter.Pointer;
            Assert.Equal(100, pointer[0]);

            // Modify through pointer
            pointer[0] = 200;

            Assert.True(((IDirectMemory)adapter).IsReadOnly);
            // In read-only mode, changes should not sync back to original
            adapter.Dispose();

            Assert.Equal(100, arrayMemory[0]); // Original should be unchanged
        }

        [Fact]
        public void ReadWriteModeTest()
        {
            var arrayMemory = new ArrayMemory<int>(5);
            arrayMemory[0] = 100;

            using var adapter = new ArrayMemoryAsDirectMemoryAdapterGeneral<int>(arrayMemory, isReadOnly: false);

            var pointer = (int*)adapter.Pointer;
            Assert.Equal(100, pointer[0]);

            // Modify through pointer
            pointer[0] = 200;

            Assert.Equal(200, *(int*)adapter.Pointer);
            Assert.Equal(100, arrayMemory[0]);
            // Manually sync changes back
            adapter.SyncToArrayMemory();

            Assert.Equal(200, arrayMemory[0]);
        }

        [Fact]
        public void SyncOnDisposeTest()
        {
            var arrayMemory = new ArrayMemory<byte>(3);
            arrayMemory[1] = 50;

            var adapter = new ArrayMemoryAsDirectMemoryAdapterGeneral<byte>(arrayMemory, isReadOnly: false);

            var pointer = (byte*)adapter.Pointer;
            pointer[1] = 75;

            // Changes should sync back on dispose
            adapter.Dispose();

            Assert.Equal(75, arrayMemory[1]);
        }

        [Fact]
        public void FileWriteBackPreservesPartialElement()
        {
            var path = System.IO.Path.GetTempFileName();
            try
            {
                System.IO.File.WriteAllBytes(path, new byte[] { 0, 0, 0, 0, 99 });
                using (var file = new FileArrayMemory<int>(path))
                {
                    file[0] = 123;
                    using (var adapter = new ArrayMemoryAsDirectMemoryAdapterGeneral<int>(file))
                    {
                        Assert.Equal(sizeof(int), adapter.Size);
                        Assert.Equal(123, *(int*)adapter.Pointer);
                        *(int*)adapter.Pointer = 321;
                    }
                    Assert.Equal(321, file[0]);
                }
                Assert.Equal(99, System.IO.File.ReadAllBytes(path)[4]);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        [Fact]
        public void ChangedLengthRejectsWriteBackAndReleasesView()
        {
            using var source = new VirtualArrayMemory<int>(3, 2);
            var adapter = new ArrayMemoryAsDirectMemoryAdapterGeneral<int>(source);
            *(int*)adapter.Pointer = 42;
            source.Resize(1);
            Assert.Throws<InvalidOperationException>(adapter.Dispose);
            Assert.Equal(0, source[0]);
            Assert.Throws<ObjectDisposedException>(() => adapter.Pointer);
            Assert.Throws<ObjectDisposedException>(adapter.SyncToArrayMemory);
            adapter.Dispose();
        }

        [Fact]
        public void PointerStabilityTest()
        {
            using var adapter = new ArrayMemoryAsDirectMemoryAdapterGeneral<long>(new ArrayMemory<long>(2));
            var pointer = adapter.Pointer;
            ((long*)pointer)[1] = 17;
            var collections = GC.CollectionCount(0);
            _ = GC.GetTotalMemory(forceFullCollection: true);
            Assert.True(GC.CollectionCount(0) > collections);
            Assert.Equal(pointer, adapter.Pointer);
            Assert.Equal(17, ((long*)pointer)[1]);
        }
    }
}
