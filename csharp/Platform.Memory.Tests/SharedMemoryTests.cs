using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Platform.Memory.Tests
{
    public class SharedMemoryTests
    {
        [Fact]
        public void TypedOperationsAndRangeCallbacksUseElementCounts()
        {
            using var storage = new HeapResizableDirectMemory();
            using var memory = new SharedMemory<int>(storage.AsRawMemory<int>());
            memory.Reserve(8);
            Assert.Equal(0, memory.Length);
            memory.GrowFilled(2, 5);
            Assert.True(memory.TryWrite(values => values[1] = 7));
            Assert.True(memory.TryRead(values => Assert.Equal(7, values[1])));
            memory.GrowZeroed(1);
            memory.GrowWith(2, index => (int)index * 10);
            memory.GrowFrom([50, 60]);
            memory.Write(1, 2, values => values.Fill(9));
            Assert.Equal(new[] { 5, 9, 9, 30, 40, 50, 60 }, memory.Read(values => values.ToArray()));
            Assert.Equal(90, memory.Read(4, 2, values => values[0] + values[1]));
            memory.Shrink(2);
            memory.Truncate(3);
            memory.Resize(4, 17);
            memory.Write(values => values[0]++);
            memory.ShrinkToFit();
            Assert.Equal(new[] { 6, 9, 9, 17 }, memory.Read(values => values.ToArray()));
            Assert.Equal(4 * sizeof(int), storage.ReservedCapacity);
            memory.Clear();
            memory.ShrinkToFit();
            Assert.Equal(0, memory.Read(0, 0, values => values.Length));
            memory.Write(0, 0, values => Assert.True(values.IsEmpty));
            Assert.Equal(0, memory.Length);
            Assert.Equal(0, storage.ReservedCapacity);
        }

        [Fact(Timeout = 10000)]
        public async Task ReadersCanOverlap()
        {
            using var memory = new SharedMemory<int>(new ManagedMemory());
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            var first = StartWorker(() => memory.Read(values =>
            {
                entered.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                return values[0];
            }));
            Task? second = null;
            try
            {
                Assert.True(entered.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                Assert.False(memory.TryWrite(_ => throw new InvalidOperationException()));
                second = StartWorker(() => Assert.Equal(7, memory.Read(values => values[0])));
                await second.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            }
            finally
            {
                release.Set();
                await Task.WhenAll(first, second ?? Task.CompletedTask);
            }
        }

        [Theory(Timeout = 10000)]
        [InlineData("write")]
        [InlineData("write-range")]
        [InlineData("filled")]
        [InlineData("zeroed")]
        [InlineData("factory")]
        [InlineData("source")]
        [InlineData("shrink")]
        [InlineData("truncate")]
        [InlineData("clear")]
        [InlineData("resize")]
        [InlineData("reserve")]
        [InlineData("fit")]
        public async Task EveryMutationWaitsForAnActiveReadCallback(string operation)
        {
            // Managed storage keeps the regression safe even if a lock is accidentally removed.
            using var memory = new SharedMemory<int>(new ManagedMemory());
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            using var attempted = new ManualResetEventSlim();
            var reader = StartWorker(() => memory.Read(values =>
            {
                entered.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                Assert.Equal(7, values[0]);
                return 0;
            }));
            Task? mutation = null;
            try
            {
                Assert.True(entered.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                mutation = StartWorker(() =>
                {
                    attempted.Set();
                    Mutate(memory, operation);
                });
                Assert.True(attempted.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                await Task.WhenAny(mutation, Task.Delay(100, TestContext.Current.CancellationToken));
                Assert.False(mutation.IsCompleted, "Mutation completed while a reader still held its span.");
            }
            finally
            {
                release.Set();
                await Task.WhenAll(reader, mutation ?? Task.CompletedTask);
            }
        }

        [Theory(Timeout = 10000)]
        [InlineData(false)]
        [InlineData(true)]
        public async Task WriteCallbackExcludesReadersAndOtherWriters(bool writer)
        {
            using var memory = new SharedMemory<int>(new ManagedMemory());
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            using var attempted = new ManualResetEventSlim();
            var first = StartWorker(() => memory.Write(values =>
            {
                entered.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                values[0] = 9;
            }));
            Task? second = null;
            try
            {
                Assert.True(entered.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                second = StartWorker(() =>
                {
                    attempted.Set();
                    if (writer)
                    {
                        memory.Write(values => Assert.Equal(9, values[0]));
                    }
                    else
                    {
                        Assert.Equal(9, memory.Read(values => values[0]));
                    }
                });
                Assert.True(attempted.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                await Task.WhenAny(second, Task.Delay(100, TestContext.Current.CancellationToken));
                Assert.False(second.IsCompleted);
            }
            finally
            {
                release.Set();
                await Task.WhenAll(first, second ?? Task.CompletedTask);
            }
        }

        [Fact(Timeout = 10000)]
        public async Task ExceptionsReleaseLocksForOtherThreadsAndPreserveBackendSemantics()
        {
            using var storage = new HeapResizableDirectMemory();
            using var memory = new SharedMemory<int>(storage.AsRawMemory<int>());
            memory.GrowFilled(1, 7);
            var error = new InvalidOperationException("Injected callback failure.");
            Assert.Same(error, Assert.Throws<InvalidOperationException>(() => memory.Read<int>(_ => throw error)));
            Assert.Same(error, Assert.Throws<InvalidOperationException>(() => memory.Read<int>(0, 1, _ => throw error)));
            Assert.Same(error, Assert.Throws<InvalidOperationException>(() => memory.Write(values =>
            {
                values[0] = 8;
                throw error;
            })));
            Assert.Same(error, Assert.Throws<InvalidOperationException>(() => memory.Write(0, 1, _ => throw error)));
            Assert.Same(error, Assert.Throws<InvalidOperationException>(() => memory.GrowWith(2, _ => throw error)));
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Read(2, 1, values => values.Length));
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Write(-1, 1, _ => { }));
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.GrowZeroed(-1));
            Assert.Throws<ArgumentNullException>(() => memory.Read<int>(null!));
            Assert.Throws<ArgumentNullException>(() => memory.Write(null!));
            Assert.Throws<ArgumentNullException>(() => memory.GrowWith(1, null!));
            Assert.Equal(1, memory.Length);
            await StartWorker(() =>
            {
                memory.GrowZeroed(1);
                memory.Write(values => values[1] = 9);
                Assert.Equal(new[] { 8, 9 }, memory.Read(values => values.ToArray()));
            }).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }

        [Fact]
        public void RecursiveAccessIsRejectedBeforeItCanInvalidateASpan()
        {
            using var storage = new HeapResizableDirectMemory();
            using var memory = new SharedMemory<int>(storage.AsRawMemory<int>());
            memory.GrowFilled(1, 7);
            memory.Read(values =>
            {
                Assert.Throws<LockRecursionException>(() => memory.Resize(1024, 0));
                Assert.Throws<LockRecursionException>(() => memory.Read(other => other.Length));
                Assert.Equal(7, values[0]);
                return 0;
            });
            memory.Write(values =>
            {
                Assert.Throws<LockRecursionException>(() => memory.Clear());
                Assert.Throws<LockRecursionException>(() => { _ = memory.Length; });
                Assert.Equal(7, values[0]);
            });
            Assert.Throws<LockRecursionException>(() => memory.GrowWith(1, _ =>
            {
                memory.ShrinkToFit();
                return 0;
            }));
            Assert.Equal(1, memory.Length);
            memory.GrowFilled(1, 9);
        }

        [Theory(Timeout = 20000)]
        [InlineData("heap")]
        [InlineData("mapped")]
        [InlineData("temporary")]
        [InlineData("mapped-native")]
        [InlineData("temporary-native")]
        public async Task ParallelAppendsAndReadModifyWritesLoseNoElements(string backend)
        {
            await WithStorage(backend, memory =>
            {
                const int workers = 4;
                const int rounds = 32;
                memory.GrowZeroed(1);
                using var start = new Barrier(workers);
                Parallel.For(0, workers, ParallelOptions(TestContext.Current.CancellationToken), worker =>
                {
                    Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                    for (var round = 0; round < rounds; round++)
                    {
                        memory.GrowFrom([1 + worker * rounds + round]);
                        memory.Write(values => values[0]++);
                        Assert.True(memory.Read(values => values[0] >= 0));
                    }
                });
                Assert.Equal(1 + workers * rounds, memory.Length);
                Assert.Equal(workers * rounds, memory.Read(0, 1, values => values[0]));
                Assert.Equal(Enumerable.Range(1, workers * rounds), memory.Read(1, workers * rounds, values => values.ToArray()).Order());
            }, TestContext.Current.CancellationToken);
        }

        [Theory(Timeout = 20000)]
        [InlineData("heap")]
        [InlineData("mapped")]
        [InlineData("temporary")]
        [InlineData("mapped-native")]
        [InlineData("temporary-native")]
        public async Task ParallelReadersAndWritersRemainValidAcrossGrowthAndUnmapping(string backend)
        {
            await WithStorage(backend, memory =>
            {
                var large = Environment.SystemPageSize / sizeof(int) + 1;
                using var start = new Barrier(4);
                Parallel.For(0, 4, ParallelOptions(TestContext.Current.CancellationToken), worker =>
                {
                    Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                    for (var round = 0; round < 32; round++)
                    {
                        if (worker == 0)
                        {
                            memory.GrowFilled(1, 7);
                            memory.GrowWith(1, _ => 7);
                            memory.Resize(large, 7);
                            memory.Reserve(large);
                            memory.Shrink(1);
                            memory.Truncate(1);
                            memory.ShrinkToFit();
                            memory.Clear();
                            memory.ShrinkToFit();
                        }
                        else if (worker == 1)
                        {
                            memory.Write(values => values.Fill(7));
                        }
                        else
                        {
                            Assert.True(memory.Read(values =>
                            {
                                foreach (var value in values)
                                {
                                    Assert.Equal(7, value);
                                }
                                return true;
                            }));
                        }
                    }
                });
                Assert.Equal(0, memory.Length);
            }, TestContext.Current.CancellationToken);
        }

        [Fact]
        public void DisposalReleasesOnlyTheWrapperAndRejectsLaterAccess()
        {
            Assert.Throws<ArgumentNullException>(() => new SharedMemory<int>(null!));
            using var storage = new HeapResizableDirectMemory();
            var raw = storage.AsRawMemory<int>();
            var memory = new SharedMemory<int>(raw);
            memory.GrowFilled(1, 7);
            memory.Dispose();
            memory.Dispose();
            Assert.Throws<ObjectDisposedException>(() => memory.Read(values => values.Length));
            Assert.Throws<ObjectDisposedException>(() => memory.Write(_ => { }));
            Assert.Throws<ObjectDisposedException>(() => memory.Clear());
            Assert.Throws<ObjectDisposedException>(() => { _ = memory.Length; });
            Assert.Equal(7, raw.AsSpan()[0]);
        }

        private static ParallelOptions ParallelOptions(CancellationToken cancellationToken) => new()
        {
            MaxDegreeOfParallelism = 4,
            CancellationToken = cancellationToken
        };

        private static Task StartWorker(Action action) => Task.Factory.StartNew(action,
            TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        private static async Task WithStorage(string backend, Action<SharedMemory<int>> action, CancellationToken cancellationToken)
        {
            var path = backend.StartsWith("mapped", StringComparison.Ordinal) ? Path.GetTempFileName() : null;
            try
            {
                using IResizableDirectMemory storage = backend switch
                {
                    "heap" => new HeapResizableDirectMemory(),
                    "mapped" => new FileMappedResizableDirectMemory(path!),
                    "mapped-native" => new FileMappedResizableDirectMemory(path!, new NativeMapper(), FileAccess.ReadWrite),
                    "temporary-native" => new TemporaryFileMappedResizableDirectMemory(new NativeMapper(), ResizableDirectMemoryBase.MinimumCapacity),
                    _ => new TemporaryFileMappedResizableDirectMemory()
                };
                storage.ShrinkToFit();
                using var memory = new SharedMemory<int>(storage.AsRawMemory<int>());
                await Task.Run(() => action(memory), cancellationToken);
            }
            finally
            {
                if (path is not null)
                {
                    File.Delete(path);
                }
            }
        }

        private static void Mutate(SharedMemory<int> memory, string operation)
        {
            switch (operation)
            {
                case "write": memory.Write(values => values[0] = 9); break;
                case "write-range": memory.Write(0, 1, values => values[0] = 9); break;
                case "filled": memory.GrowFilled(1, 9); break;
                case "zeroed": memory.GrowZeroed(1); break;
                case "factory": memory.GrowWith(1, _ => 9); break;
                case "source": memory.GrowFrom([9]); break;
                case "shrink": memory.Shrink(1); break;
                case "truncate": memory.Truncate(0); break;
                case "clear": memory.Clear(); break;
                case "resize": memory.Resize(2, 9); break;
                case "reserve": memory.Reserve(1); break;
                case "fit": memory.ShrinkToFit(); break;
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private sealed class ManagedMemory : IRawMemory<int>
        {
            private int[] _values = [7];
            public long Length => _values.Length;
            public Span<int> AsSpan() => _values;
            public Span<int> Slice(long start, int length) => _values.AsSpan(checked((int)start), length);
            public void GrowFilled(long count, int value) => _values = [.. _values, .. Enumerable.Repeat(value, (int)count)];
            public void GrowZeroed(long count) => GrowFilled(count, 0);
            public void GrowWith(long count, Func<long, int> factory) => GrowFilled(count, factory(Length));
            public void GrowFrom(ReadOnlySpan<int> source) => _values = [.. _values, .. source];
            public void Shrink(long count) => Truncate(Length - count);
            public void Truncate(long length) => _values = _values[..(int)length];
            public void Clear() => _values = [];
            public void Resize(long length, int fill) => GrowFilled(length - Length, fill);
            public void Reserve(long additional)
            {
                // The managed test backend has no separate reservation.
            }
            public void ShrinkToFit()
            {
                // Managed arrays already have exactly the initialized length.
            }
        }
    }
}
