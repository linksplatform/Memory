using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Xunit;

#pragma warning disable CS0618 // Exercise the compatibility setters for explicit capacity changes.

namespace Platform.Memory.Tests
{
    public class FileMappingTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReadOnlyMappingUsesTheExactLengthOfAReadOnlyFile(bool native)
        {
            var path = Path.GetTempFileName();
            var originalAttributes = File.GetAttributes(path);
            UnixFileMode originalMode = default;
            if (!OperatingSystem.IsWindows())
            {
                originalMode = File.GetUnixFileMode(path);
            }

            try
            {
                byte[] contents = [1, 2, 3, 4, 5];
                File.WriteAllBytes(path, contents);
                if (OperatingSystem.IsWindows())
                {
                    File.SetAttributes(path, originalAttributes | FileAttributes.ReadOnly);
                }
                else
                {
                    File.SetUnixFileMode(path, UnixFileMode.UserRead);
                }

                var mapper = CreateMapper(native);
                using (var memory = new FileMappedResizableDirectMemory(path, mapper, FileAccess.Read))
                using (var otherReader = new FileMappedResizableDirectMemory(path, FileAccess.Read))
                {
                    IResizableDirectMemory storage = memory;
                    Assert.True(storage.IsReadOnly);
                    Assert.Equal(contents.Length, storage.UsedCapacity);
                    Assert.Equal(contents.Length, storage.ReservedCapacity);
                    Assert.Equal(contents, memory.AsReadOnlySpan<byte>().ToArray());
                    Assert.Equal(contents, otherReader.AsReadOnlySpan<byte>().ToArray());
                    Assert.Equal(BitConverter.ToInt32(contents), memory.AsReadOnlySpan<int>()[0]);
                    Assert.Equal(1, memory.AsReadOnlySpan<int>().Length);
                    Assert.Equal(contents[2..], memory.AsReadOnlySpan<byte>(2, 3).ToArray());
                    Assert.True(memory.AsReadOnlySpan<int>(contents.Length, 0).IsEmpty);
                    Assert.Throws<ArgumentOutOfRangeException>(() => memory.AsReadOnlySpan<int>(2, 1));
                    Assert.Throws<ArgumentOutOfRangeException>(() => memory.AsReadOnlySpan<byte>(-1, 1));
                    Assert.Throws<NotSupportedException>(() => storage.ReservedCapacity++);
                    Assert.Throws<NotSupportedException>(() => storage.UsedCapacity--);
                    Assert.Throws<NotSupportedException>(() => storage.UsedCapacity++);
                    storage.UsedCapacity = contents.Length;
                    Assert.True(storage.TryGrow(0));
                    Assert.False(storage.TryGrow(1));
                    memory.Flush();
                    memory.Flush(1, 1);
                    memory.Sync();
                    Assert.Equal(contents.Length, new FileInfo(path).Length);

                    using var adapter = new DirectMemoryAsArrayMemoryAdapter<byte>(storage);
                    Assert.Equal(contents[0], adapter[0]);
                    Assert.Throws<NotSupportedException>(() => adapter[0] = 9);
                }

                Assert.Equal(contents, File.ReadAllBytes(path));
            }
            finally
            {
                if (OperatingSystem.IsWindows())
                {
                    File.SetAttributes(path, originalAttributes);
                }
                else
                {
                    File.SetUnixFileMode(path, originalMode);
                }
                File.Delete(path);
            }
        }

        [Fact]
        public void FailedReadOnlyMappingReportsTheAllocationErrorAndClosesTheFile()
        {
            var path = Path.GetTempFileName();
            try
            {
                byte[] contents = [43];
                File.WriteAllBytes(path, contents);
                var mapError = new IOException("Injected mapping failure.");
                var mapper = new RecordingMapper { NextMapError = mapError };

                var error = Assert.Throws<AllocationException>(() => new FileMappedResizableDirectMemory(path, mapper, FileAccess.Read));

                Assert.Same(mapError, error.InnerException);
                using var handle = File.OpenHandle(path, access: FileAccess.ReadWrite, share: FileShare.None);
                var stored = new byte[contents.Length];
                Assert.Equal(contents.Length, RandomAccess.Read(handle, stored, 0));
                Assert.Equal(contents, stored);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReadOnlyMappingSupportsEmptyFilesAndRequiresAnExistingFile(bool native)
        {
            var path = Path.GetTempFileName();
            var mapper = CreateMapper(native);
            try
            {
                var empty = new FileMappedResizableDirectMemory(path, mapper, FileAccess.Read);
                using (empty)
                {
                    Assert.True(empty.IsReadOnly);
                    Assert.Equal(IntPtr.Zero, empty.Pointer);
                    Assert.Equal(0, empty.ReservedCapacity);
                    Assert.True(empty.AsReadOnlySpan<byte>().IsEmpty);
                    Assert.Throws<NotSupportedException>(() => empty.ReservedCapacity = 1);
                    IResizableDirectMemory resizable = empty;
                    resizable.Resize(0);
                    resizable.Reserve(0);
                    resizable.ShrinkToFit();
                    Assert.Throws<NotSupportedException>(() => resizable.Resize(1));
                    Assert.Throws<NotSupportedException>(() => resizable.Reserve(1));
                    empty.Flush();
                    empty.Sync();
                }
                Assert.Throws<ObjectDisposedException>(() => empty.AsReadOnlySpan<byte>());
                Assert.Equal(0, new FileInfo(path).Length);
                File.Delete(path);
                Assert.Throws<FileNotFoundException>(() => new FileMappedResizableDirectMemory(path, mapper, FileAccess.Read));
                Assert.False(File.Exists(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void WritableMappingGrowsFlushesAndPersistsTheUsedBytes(bool native)
        {
            var path = Path.GetTempFileName();
            try
            {
                var mapper = CreateMapper(native);
                var page = checked((int)ResizableDirectMemoryBase.MinimumCapacity);
                using (var writer = new FileMappedResizableDirectMemory(path, mapper, minimumReservedCapacity: 0))
                {
                    writer.UsedCapacity = page;
                    Marshal.WriteByte(writer.Pointer, page - 1, 31);

                    var cached = writer.Pointer;
                    writer.PointerChanged += (_, current) => cached = current;
                    writer.ReservedCapacity = page + 1;
                    writer.UsedCapacity++;
                    Assert.Equal(writer.Pointer, cached);
                    Assert.Equal(31, writer.AsReadOnlySpan<byte>()[page - 1]);
                    Assert.Equal(0, writer.AsReadOnlySpan<byte>()[page]);
                    Marshal.WriteByte(writer.Pointer, page, 57);
                    writer.Flush();

                    using var reader = new FileMappedResizableDirectMemory(path, mapper, FileAccess.Read);
                    Assert.Equal(new byte[] { 31, 57 }, reader.AsReadOnlySpan<byte>(page - 1, 2).ToArray());
                    writer.UsedCapacity--;
                }
                Assert.Equal(page, new FileInfo(path).Length);
                Assert.Equal(31, File.ReadAllBytes(path)[page - 1]);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void CustomMapperReceivesTheMappingLifecycleAndFailedMapKeepsTheOldView()
        {
            var path = Path.GetTempFileName();
            var mapper = new RecordingMapper();
            try
            {
                using (var writer = new FileMappedResizableDirectMemory(path, mapper, FileAccess.ReadWrite))
                {
                    var capacity = writer.ReservedCapacity;
                    var address = writer.Pointer;
                    var cached = address;
                    writer.PointerChanged += (_, current) => cached = current;
                    Marshal.WriteByte(address, 43);
                    writer.UsedCapacity = 1;
                    var mapError = new IOException("Injected mapping failure.");
                    mapper.NextMapError = mapError;

                    var error = Assert.Throws<AllocationException>(() => writer.ReservedCapacity = capacity + 1);
                    Assert.Same(mapError, error.InnerException);
                    Assert.Equal(capacity, new FileInfo(path).Length);
                    Assert.Equal(capacity, writer.ReservedCapacity);
                    Assert.Equal(writer.Pointer, cached);
                    Assert.Equal(43, writer.AsReadOnlySpan<byte>()[0]);
                    if (!OperatingSystem.IsWindows())
                    {
                        Assert.Equal(address, writer.Pointer);
                    }

                    var unmapsAfterFailure = mapper.Unmaps;
                    var flushesAfterFailure = mapper.Flushes;
                    var attemptsAfterFailure = mapper.MapAttempts;
                    writer.ReservedCapacity = capacity + 1;
                    writer.Flush();
                    Assert.Equal(attemptsAfterFailure + 1, mapper.MapAttempts);
                    Assert.Equal(unmapsAfterFailure + 1, mapper.Unmaps);
                    Assert.Equal(flushesAfterFailure + 2, mapper.Flushes);
                }
                Assert.Equal(mapper.MapAttempts - 1, mapper.Unmaps);
                Assert.Equal(mapper.Unmaps + 1, mapper.Flushes);
                Assert.Equal(new byte[] { 43 }, File.ReadAllBytes(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        internal static IMapper CreateMapper(bool native) => native ? new NativeMapper() : new MemoryMappedFileMapper();

        private sealed class RecordingMapper : IMapper
        {
            private readonly IMapper _inner = new MemoryMappedFileMapper();

            internal IOException? NextMapError { get; set; }
            internal int MapAttempts { get; private set; }
            internal int Unmaps { get; private set; }
            internal int Flushes { get; private set; }

            public SafeBuffer Map(SafeFileHandle fileHandle, long capacity, FileAccess access)
            {
                MapAttempts++;
                var view = _inner.Map(fileHandle, capacity, access);
                if (NextMapError is { } error)
                {
                    NextMapError = null;
                    _inner.Unmap(view);
                    throw error;
                }
                return view;
            }

            public void Unmap(SafeBuffer view)
            {
                Unmaps++;
                _inner.Unmap(view);
            }

            public void Flush(SafeBuffer view)
            {
                Flushes++;
                _inner.Flush(view);
            }
        }
    }
}
