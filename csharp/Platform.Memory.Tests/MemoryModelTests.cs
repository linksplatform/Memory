using System;
using System.Collections.Generic;
using System.IO;
using CsCheck;
using Xunit;

namespace Platform.Memory.Tests
{
    public class MemoryModelTests
    {
        private const int Samples = 40;
        private const int MaxCommands = 24;
        private const int MaxResize = 8;

        private enum Operation { Grow, Shrink, Write, Reopen, TrimReservation }

        [Fact]
        public void ManagedArrayWritesMatchList() => SampleArrayWrites(() => new ArrayMemory<int>(8));

        [Fact]
        public void DirectMemoryAdapterWritesMatchList() => SampleArrayWrites(() =>
        {
            var memory = new HeapResizableDirectMemory();
            memory.Resize(8 * sizeof(int));
            return new DirectMemoryAsArrayMemoryAdapter<int>(memory);
        });

        [Fact]
        public void FileArrayMatchesListAcrossWritesGrowthTruncationAndReopen()
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Commands(Operation.Grow, Operation.Shrink, Operation.Write, Operation.Reopen).Sample(commands =>
            {
                var model = new List<int>();
                var memory = new FileArrayMemory<int>(path);
                try
                {
                    foreach (var (kind, offset, value) in commands)
                    {
                        int amount = offset % MaxResize + 1;
                        switch (kind)
                        {
                            case Operation.Grow:
                                memory[model.Count + amount - 1] = value;
                                model.AddRange(new int[amount - 1]);
                                model.Add(value);
                                break;
                            case Operation.Shrink:
                                ShrinkList(model, amount);
                                // FileArrayMemory grows on write. Truncate between open instances.
                                memory.Dispose();
                                using (var file = File.OpenWrite(path))
                                {
                                    file.SetLength((long)model.Count * sizeof(int));
                                }
                                memory = new FileArrayMemory<int>(path);
                                break;
                            case Operation.Write when model.Count == 0:
                                break;
                            case Operation.Write:
                                int index = offset % model.Count;
                                memory[index] = value;
                                model[index] = value;
                                break;
                            case Operation.Reopen:
                                memory.Dispose();
                                memory = new FileArrayMemory<int>(path);
                                break;
                            default:
                                throw new InvalidOperationException($"Unexpected file-array operation {kind}.");
                        }

                        AssertArrayMatchesList(model, memory);
                    }
                }
                finally
                {
                    memory.Dispose();
                    File.Delete(path);
                }
            }, iter: Samples, threads: 1);
        }

        [Fact]
        public void HeapMatchesListAcrossResizes() => SampleResizes(() => new HeapResizableDirectMemory());

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TemporaryMappingMatchesListAcrossResizes(bool native) =>
            SampleResizes(() => new TemporaryFileMappedResizableDirectMemory(FileMappingTests.CreateMapper(native), 1));

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PersistentMappingMatchesListAcrossResizesAndReopen(bool native)
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            var mapper = FileMappingTests.CreateMapper(native);
            SampleResizes(() => new FileMappedResizableDirectMemory(path, mapper, 1) { FlushOnDispose = false }, path);
        }

        private static Gen<(Operation Kind, int Offset, int Value)[]> Commands(params Operation[] operations) =>
            Gen.Select(Gen.OneOf(operations), Gen.Int[0, MaxCommands * MaxResize - 1], Gen.Int,
                (kind, offset, value) => (kind, offset, value)).Array[1, MaxCommands];

        private static void SampleArrayWrites(Func<IArrayMemory<int>> create)
        {
            Gen.Select(Gen.Int[0, 7], Gen.Int, (index, value) => (index, value)).Array[1, MaxCommands].Sample(writes =>
            {
                var memory = create();
                using var owner = memory as IDisposable;
                var model = new List<int>(new int[8]);
                foreach (var (index, value) in writes)
                {
                    memory[index] = value;
                    model[index] = value;
                    AssertArrayMatchesList(model, memory);
                }
            }, iter: Samples, threads: 1);
        }

        private static void AssertArrayMatchesList(List<int> model, IArrayMemory<int> memory)
        {
            Assert.Equal(model.Count, memory.Length);
            Assert.Equal((long)model.Count * sizeof(int), memory.Size);
            for (var index = 0; index < model.Count; index++)
            {
                Assert.Equal(model[index], memory[index]);
            }
        }

        private static void SampleResizes(Func<IResizableDirectMemory> open, string? persistentPath = null)
        {
            var commands = persistentPath is null
                ? Commands(Operation.Grow, Operation.Shrink, Operation.Write, Operation.TrimReservation)
                : Commands(Operation.Grow, Operation.Shrink, Operation.Write, Operation.TrimReservation, Operation.Reopen);
            commands.Sample(sequence =>
            {
                var model = new List<int>();
                var storage = open();
                try
                {
                    var memory = storage.AsRawMemory<int>();
                    foreach (var (kind, offset, value) in sequence)
                    {
                        int amount = offset % MaxResize + 1;
                        switch (kind)
                        {
                            case Operation.Grow:
                                memory.GrowZeroed(amount);
                                model.AddRange(new int[amount]);
                                break;
                            case Operation.Shrink:
                                memory.Shrink(Math.Min(amount, model.Count));
                                ShrinkList(model, amount);
                                break;
                            case Operation.Write when model.Count == 0:
                                break;
                            case Operation.Write:
                                int index = offset % model.Count;
                                memory.AsSpan()[index] = value;
                                model[index] = value;
                                break;
                            case Operation.TrimReservation:
                                memory.ShrinkToFit();
                                Assert.Equal(storage.UsedCapacity, storage.ReservedCapacity);
                                break;
                            case Operation.Reopen:
                                storage.Dispose();
                                Assert.Equal((long)model.Count * sizeof(int), new FileInfo(persistentPath!).Length);
                                storage = open();
                                memory = storage.AsRawMemory<int>();
                                break;
                            default:
                                throw new InvalidOperationException($"Unexpected direct-memory operation {kind}.");
                        }

                        Assert.Equal(model.Count, memory.Length);
                        Assert.Equal((long)model.Count * sizeof(int), storage.UsedCapacity);
                        Assert.Equal(model, memory.AsSpan().ToArray());
                    }
                }
                finally
                {
                    storage.Dispose();
                    if (persistentPath is not null)
                    {
                        File.Delete(persistentPath);
                    }
                }
            }, iter: Samples, threads: 1);
        }

        private static void ShrinkList(List<int> model, int amount)
        {
            int length = Math.Max(0, model.Count - amount);
            model.RemoveRange(length, model.Count - length);
        }
    }
}
