using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CsCheck;
using Xunit;

namespace Platform.Memory.Tests
{
    public sealed class DistributedTypedMemoryTests
    {
        private static readonly Func<int, IResizableDirectMemory> Heap = _ => new HeapResizableDirectMemory();

        [Fact]
        public void RawMemoryRetainsReservationsAndExposesOnlyContiguousViews()
        {
            var created = 0;
            using var memory = new DistributedDirectMemory<int>(2, _ => Heap(created++));
            IRawMemory<int> raw = memory;
            raw.Reserve(5);
            Assert.Equal(3, created);
            Assert.True(raw.AsSpan().IsEmpty);
            Assert.Equal(0, memory.SegmentCount);
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.GetSegment(0));

            raw.Resize(1, 7);
            raw.AsSpan()[0] = 9;
            raw.Reserve(4);
            Assert.Throws<IOException>(() => raw.GrowWith(4, i => i == 4 ? throw new IOException() : (int)i));
            Assert.Equal(new[] { 9 }, raw.AsSpan().ToArray());
            raw.Resize(5, 42);
            Assert.Throws<NotSupportedException>(() => raw.AsSpan());
            Assert.Throws<ArgumentOutOfRangeException>(() => raw.Slice(1, 2));
            raw.Slice(2, 2).Fill(8);
            Assert.Equal(new[] { 9, 42, 8, 8, 42 }, memory.Enumerate());

            raw.Shrink(2);
            raw.Truncate(1);
            raw.Clear();
            raw.GrowZeroed(5);
            Assert.Equal(new int[5], memory.Enumerate());
            Assert.Equal(3, created);
            raw.Resize(2, 0);
            raw.ShrinkToFit();
            raw.GrowFilled(1, 3);
            Assert.Equal(4, created);
            Assert.Equal(new[] { 0, 0, 3 }, memory.Enumerate());
        }

        [Fact]
        public void UsesTheSameInitializedOperationsAsSegmented()
        {
            using var memory = new DistributedDirectMemory<int>(3, Heap);
            Assert.True(memory.IsEmpty);
            Assert.Equal((2L, 1L), DistributedDirectMemory.Locate(7, 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DistributedDirectMemory<int>(0, Heap));

            memory.GrowFrom(new[] { 0, 1, 2, 3, 4, 5, 6 });
            Assert.Equal(3, memory.SegmentCount);
            Assert.Equal(new[] { 3, 4, 5 }, memory.GetChunk(1).ToArray());
            Assert.False(memory.TryGet(7, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => memory[7]);
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Slice(2, 2));

            memory.GrowFilled(2, 9);
            memory.GrowWith(1, index => (int)index - 1);
            memory.Push(10);
            Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 9, 9, 8, 10 }, memory.Enumerate());
            memory[0] = 100;
            var order = new List<int>();
            memory.ForEachChunk((chunk, index) =>
            {
                chunk[0]++;
                order.Add(index);
            }, reverse: true);
            Assert.Equal(new[] { 3, 2, 1, 0 }, order);
            Assert.Equal(101, memory[0]);
            Assert.Equal(10, memory.Enumerate(reverse: true).First());

            memory.GrowZeroed(2);
            Assert.Equal(new[] { 0, 0 }, memory.Enumerate(reverse: true).Take(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Shrink(memory.Length + 1));
            memory.Shrink(5);
            Assert.Equal(3, memory.SegmentCount);
            memory.Truncate(100);
            Assert.Equal(8, memory.Length);
            memory.Clear();
            Assert.Empty(memory.Enumerate());
            Assert.Equal(0, memory.SegmentCount);
        }

        [Fact]
        public void GrowthCallbacksKeepCompletedChunksAfterAFailure()
        {
            using var memory = new DistributedDirectMemory<int>(2, index =>
                index == 2 ? throw new IOException("missing storage") : Heap(index));
            Assert.Throws<IOException>(() => memory.GrowFilled(5, 7));
            Assert.Equal(new[] { 7, 7, 7, 7 }, memory.Enumerate());
            Assert.Equal(2, memory.SegmentCount);
            memory.Factory = Heap;
            memory.Push(11);
            Assert.Equal(11, memory[4]);

            memory.Truncate(1);
            Assert.Throws<InvalidOperationException>(() => memory.GrowSegments(4, (chunk, offset) =>
            {
                chunk.Fill(42);
                if (offset > 0)
                {
                    memory.Clear();
                }
            }));
            Assert.Equal(new[] { 7, 42 }, memory.Enumerate());
            Assert.Equal(1, memory.SegmentCount);
            memory.Push(19);
            Assert.Equal(new[] { 7, 42, 19 }, memory.Enumerate());
        }

        [Fact]
        public void RejectsNonemptyFactorySegmentsAndFailedBackingReservations()
        {
            using var invalid = new DistributedDirectMemory<byte>(2, _ =>
            {
                var segment = new HeapResizableDirectMemory();
                segment.Resize(1);
                return segment;
            });
            Assert.Throws<InvalidOperationException>(() => invalid.Push(7));
            Assert.Equal(0, invalid.SegmentCount);

            using var fixedSize = new DistributedDirectMemory<byte>(Environment.SystemPageSize + 1, _ => new FixedSegment());
            Assert.Throws<NotSupportedException>(() => fixedSize.GrowZeroed(Environment.SystemPageSize + 1));
            Assert.Equal(0, fixedSize.SegmentCount);
            fixedSize.Push(42);
            Assert.Equal(42, fixedSize[0]);
        }

        private sealed class FixedSegment : HeapResizableDirectMemory
        {
            protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
            {
                if (oldReservedCapacity != 0)
                {
                    throw new NotSupportedException("The segment has a fixed reservation.");
                }
                base.OnReservedCapacityChanged(oldReservedCapacity, newReservedCapacity);
            }
        }

        [Fact]
        public void CopiesAnAliasedTailEvenWhenTheBackingMustRemap()
        {
            using var memory = new DistributedDirectMemory<int>(5, _ =>
                new TemporaryFileMappedResizableDirectMemory { GrowthStep = 1 });
            memory.GrowFrom(new[] { 2, 4, 8 });
            memory.GetSegment(0).ShrinkToFit();
            memory.GrowFrom(memory.GetChunk(0));
            Assert.Equal(new[] { 2, 4, 8, 2, 4, 8 }, memory.Enumerate());
        }

        [Fact]
        public void AdoptsSegmentsAndTransfersOwnership()
        {
            using var full = Heap(0);
            using var last = Heap(1);
            using var empty1 = Heap(2);
            using var empty2 = Heap(3);
            new RawMemory<int>(full).GrowFrom(new[] { 1, 2 });
            new RawMemory<int>(last).GrowFilled(1, 3);

            Assert.Throws<ArgumentException>(() => DistributedDirectMemory<int>.FromSegments(2, new[] { last, full }, Heap));
            using var memory = DistributedDirectMemory<int>.FromSegments(2, new[] { full, last, empty1, empty2 }, Heap);
            Assert.Equal(2, memory.SegmentCount);
            Assert.Equal(new[] { 1, 2, 3 }, memory.Enumerate());
            var parts = memory.IntoParts();
            Assert.Equal(new[] { full, last }, parts.Segments);
            Assert.Throws<ObjectDisposedException>(() => memory.Length);
            using var reused = DistributedDirectMemory<int>.FromSegments(2, parts.Segments, parts.Factory);
            reused.GrowFrom(new[] { 4, 5 });
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, reused.Enumerate());
        }

        [Fact]
        public void PlacesFilesRoundRobinAndReopensTheirExactLengths()
        {
            var name = Guid.NewGuid().ToString("N");
            var roots = new[]
            {
                Environment.GetEnvironmentVariable("PLATFORM_MEMORY_SEGMENT_ROOT_A") ?? Path.GetTempPath(),
                Environment.GetEnvironmentVariable("PLATFORM_MEMORY_SEGMENT_ROOT_B") ?? Path.GetTempPath()
            };
            var paths = new[] { Path.Combine(roots[0], name + "-first"), Path.Combine(roots[1], name + "-second") };
            var perFile = Environment.SystemPageSize / sizeof(int);
            try
            {
                using (var memory = DistributedDirectMemory<int>.CreateFileBacked(perFile, paths, "sample"))
                {
                    memory.GrowFilled(perFile * 2 + 5, 7);
                    memory[perFile] = 42;
                    Assert.Equal(3, memory.SegmentCount);
                    Assert.True(File.Exists(Path.Combine(paths[0], "sample_segment_00000000.dat")));
                    Assert.True(File.Exists(Path.Combine(paths[1], "sample_segment_00000001.dat")));
                    Assert.True(File.Exists(Path.Combine(paths[0], "sample_segment_00000002.dat")));
                    memory.Truncate(perFile + 5);
                }
                Assert.Equal(Environment.SystemPageSize, new FileInfo(Path.Combine(paths[0], "sample_segment_00000000.dat")).Length);
                Assert.Equal(5 * sizeof(int), new FileInfo(Path.Combine(paths[1], "sample_segment_00000001.dat")).Length);
                Assert.Equal(0, new FileInfo(Path.Combine(paths[0], "sample_segment_00000002.dat")).Length);
                Assert.Throws<IOException>(() => DistributedDirectMemory<int>.OpenFiles(perFile, paths, "sample", perFile + 4));

                using var reopened = DistributedDirectMemory<int>.OpenFiles(perFile, paths, "sample", perFile + 5);
                Assert.Equal(42, reopened[perFile]);
                Assert.All(reopened.Enumerate().Take(perFile), value => Assert.Equal(7, value));
                reopened.GrowZeroed(perFile);
                Assert.All(reopened.Enumerate().Skip(perFile + 5), value => Assert.Equal(0, value));
            }
            finally
            {
                foreach (var path in paths)
                {
                    if (Directory.Exists(path))
                    {
                        Directory.Delete(path, recursive: true);
                    }
                }
            }
        }

        [Fact]
        public void MatchTheListModelAcrossPageSizedFileSegmentsAndReopen()
        {
            var segmentLength = Environment.SystemPageSize / sizeof(int);
            var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            var paths = new[] { Path.Combine(root, "first"), Path.Combine(root, "second") };
            try
            {
                Gen.Select(Gen.Int[0, 4], Gen.Int[1, segmentLength + 1], Gen.Int, (kind, count, value) =>
                    (kind, count, value)).Array[1, 12].Sample(operations =>
                {
                    var prefix = Guid.NewGuid().ToString("N");
                    var memory = DistributedDirectMemory<int>.CreateFileBacked(segmentLength, paths, prefix);
                    var model = new List<int>();
                    try
                    {
                        foreach (var (kind, count, value) in operations)
                        {
                            switch (kind)
                            {
                                case 0:
                                    memory.Reserve(count);
                                    memory.Resize(memory.Length + count, value);
                                    model.AddRange(Enumerable.Repeat(value, count));
                                    break;
                                case 1:
                                    memory.GrowZeroed(count);
                                    model.AddRange(new int[count]);
                                    break;
                                case 2:
                                    int remove = Math.Min(model.Count, count);
                                    memory.Shrink(remove);
                                    model.RemoveRange(model.Count - remove, remove);
                                    break;
                                case 3:
                                    if (model.Count != 0)
                                    {
                                        int index = count % model.Count;
                                        memory[index] = value;
                                        model[index] = value;
                                    }
                                    break;
                                case 4:
                                    memory.Dispose();
                                    memory = DistributedDirectMemory<int>.OpenFiles(segmentLength, paths, prefix, model.Count);
                                    break;
                                default:
                                    throw new InvalidOperationException($"Unexpected segmented-memory operation {kind}.");
                            }
                            Assert.Equal(model, memory.Enumerate());
                            Assert.Equal((model.Count + segmentLength - 1) / segmentLength, memory.SegmentCount);
                        }
                    }
                    finally
                    {
                        memory.Dispose();
                        foreach (var path in paths)
                        {
                            foreach (var file in Directory.GetFiles(path, prefix + "_segment_*.dat"))
                            {
                                File.Delete(file);
                            }
                        }
                    }
                }, iter: 25, threads: 1);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
