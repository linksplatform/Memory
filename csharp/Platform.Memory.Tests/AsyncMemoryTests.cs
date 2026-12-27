using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Platform.Memory.Tests
{
    public class AsyncMemoryTests
    {
        [Fact(Timeout = 15000)]
        public async Task FactoryAndAllOperationsRunOnOneDedicatedThread()
        {
            using var release = new ManualResetEventSlim();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            TrackingMemory? backend = null;
            var creation = AsyncMemory<int>.CreateAsync(() =>
            {
                entered.SetResult();
                if (!release.Wait(TimeSpan.FromSeconds(10))) { throw new TimeoutException(); }
                backend = new TrackingMemory();
                return backend;
            }, memory => ((TrackingMemory)memory).Dispose(), memory => ((TrackingMemory)memory).Flush());

            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                Assert.False(creation.IsCompleted);
            }
            finally
            {
                release.Set();
            }

            await using var memory = await creation;
            var workerId = await memory.WithAsync(values =>
            {
                values.Reserve(3);
                return Environment.CurrentManagedThreadId;
            });
            await memory.ReserveAsync(3);
            await memory.GrowAsync(3, 7);
            await memory.WriteAsync(1, new[] { 9 });
            Assert.Equal(new[] { 7, 9, 7 }, await memory.ReadAsync(0, 3));
            Assert.Equal(3, await memory.GetLengthAsync());
            await memory.ResizeAsync(2);
            await memory.ShrinkToFitAsync();
            await memory.FlushAsync();
            await memory.DisposeAsync();

            Assert.NotNull(backend);
            Assert.Equal(backend.OwnerThread, workerId);
            Assert.False(backend.OwnerIsThreadPoolThread);
            Assert.All(backend.Threads, thread => Assert.Equal(backend.OwnerThread, thread));
            Assert.Contains("flush", backend.Operations);
            Assert.Equal("dispose", backend.Operations[^1]);
            Assert.Equal(1, backend.DisposeCount);
        }

        [Theory(Timeout = 15000)]
        [InlineData("heap")]
        [InlineData("mapped")]
        [InlineData("native")]
        [InlineData("temporary")]
        public async Task TypedOperationsPreserveContentsAndMappedFiles(string backend)
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                await using (var memory = await AsyncMemory<int>.CreateAsync(() => backend switch
                {
                    "heap" => new HeapResizableDirectMemory(0, zeroInitialize: false),
                    "mapped" => new FileMappedResizableDirectMemory(path),
                    "native" => new FileMappedResizableDirectMemory(path, new NativeMapper(), 1),
                    _ => new TemporaryFileMappedResizableDirectMemory()
                }))
                {
                    await memory.GrowAsync(3, 42).AsTask().WaitAsync(TestContext.Current.CancellationToken);
                    await memory.WriteAsync(1, new[] { 8, 9 });
                    var copy = await memory.ReadAsync(0, 3);
                    copy[0] = 100;
                    Assert.Equal(new[] { 42, 8, 9 }, await memory.ReadAsync(0, 3));
                    await memory.ShrinkAsync(2);
                    await memory.GrowZeroedAsync(2);
                    Assert.Equal(new[] { 42, 0, 0 }, await memory.ReadAsync(0, 3));
                    await memory.SyncAsync();
                    await memory.ResizeAsync(1);
                    await memory.GrowAsync(2);
                    Assert.Equal(new[] { 42, 0, 0 }, await memory.ReadAsync(0, 3));
                    await memory.ReserveAsync(5);
                    Assert.Equal(3, await memory.GetLengthAsync());
                    await memory.ResizeAsync(5, 6);
                    await memory.ShrinkToFitAsync();
                    await memory.FlushAsync();
                    await memory.WriteAsync(5, ReadOnlyMemory<int>.Empty);
                    Assert.Empty(await memory.ReadAsync(5, 0));
                }

                if (backend is "mapped" or "native")
                {
                    Assert.Equal(5 * sizeof(int), new FileInfo(path).Length);
                    using var reopened = new FileMappedResizableDirectMemory(path, FileAccess.Read);
                    Assert.Equal(new[] { 42, 0, 0, 6, 6 }, reopened.AsReadOnlySpan<int>().ToArray());
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact(Timeout = 15000)]
        public async Task DisposalDrainsAcceptedRequestsAndRejectsNewRequests()
        {
            using var release = new ManualResetEventSlim();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            TrackingMemory? backend = null;
            await using var memory = await AsyncMemory<int>.CreateAsync(() =>
            {
                backend = new TrackingMemory
                {
                    BeforeGrow = () =>
                    {
                        entered.SetResult();
                        if (!release.Wait(TimeSpan.FromSeconds(10))) { throw new TimeoutException(); }
                    }
                };
                return backend;
            }, raw => ((TrackingMemory)raw).Dispose());

            var growth = memory.GrowAsync(2, 4);
            Task disposal;
            Task repeatedDisposal;
            ValueTask write;
            ValueTask<int[]> read;
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                Assert.False(growth.IsCompleted);
                write = memory.WriteAsync(1, new[] { 8 });
                read = memory.ReadAsync(0, 2);
                disposal = memory.DisposeAsync().AsTask();
                repeatedDisposal = memory.DisposeAsync().AsTask();
                Assert.False(disposal.IsCompleted);
                await Assert.ThrowsAsync<ObjectDisposedException>(() => memory.GetLengthAsync().AsTask());
            }
            finally
            {
                release.Set();
            }

            await growth;
            await write;
            Assert.Equal(new[] { 4, 8 }, await read);
            await Task.WhenAll(disposal, repeatedDisposal);
            Assert.Equal(1, backend!.DisposeCount);
            Assert.Equal(new[] { "grow", "slice", "slice", "dispose" }, backend.Operations);
        }

        [Fact(Timeout = 15000)]
        public async Task ConcurrentCallersCanWriteAndReadSeparateRanges()
        {
            await using var memory = await AsyncMemory<int>.CreateAsync(() => new HeapResizableDirectMemory());
            await memory.GrowAsync(32);
            await Task.WhenAll(Enumerable.Range(0, 32).Select(async index =>
            {
                await memory.WriteAsync(index, new[] { index + 1 });
                Assert.Equal(new[] { index + 1 }, await memory.ReadAsync(index, 1));
            })).WaitAsync(TestContext.Current.CancellationToken);
            Assert.Equal(Enumerable.Range(1, 32), await memory.ReadAsync(0, 32));
        }

        [Fact(Timeout = 15000)]
        public async Task ValidationAndOperationFailuresDoNotStopTheWorker()
        {
            var flushError = new IOException("Injected flush failure.");
            await using var memory = await AsyncMemory<int>.CreateAsync(
                () => new TrackingMemory(), raw => ((TrackingMemory)raw).Dispose(), _ => throw flushError);
            await memory.GrowAsync(2, 3).AsTask().WaitAsync(TestContext.Current.CancellationToken);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => memory.ReadAsync(-1, 1).AsTask());
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => memory.ReadAsync(0, -1).AsTask());
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => memory.ReadAsync(long.MaxValue, 1).AsTask());
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => memory.ReadAsync(1, 2).AsTask());
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => memory.WriteAsync(2, new[] { 1 }).AsTask());
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => memory.GrowAsync(-1).AsTask());
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => memory.ResizeAsync(-1).AsTask());
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => memory.ReserveAsync(-1).AsTask());
            await Assert.ThrowsAsync<CapacityOverflowException>(() => memory.GrowAsync(long.MaxValue).AsTask());
            Assert.Same(flushError, await Assert.ThrowsAsync<IOException>(() => memory.FlushAsync().AsTask()));
            Assert.Equal(new[] { 3, 3 }, await memory.ReadAsync(0, 2));
        }

        [Fact(Timeout = 15000)]
        public async Task FactoryFailuresPropagateAndFailedTypedAdaptersReleaseStorage()
        {
            var factoryError = new IOException("Injected factory failure.");
            Assert.Same(factoryError, await Assert.ThrowsAsync<IOException>(() =>
                AsyncMemory<int>.CreateAsync((Func<IResizableDirectMemory>)(() => throw factoryError))
                    .AsTask().WaitAsync(TestContext.Current.CancellationToken)));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                AsyncMemory<int>.CreateAsync(() => (IResizableDirectMemory)null!).AsTask());
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                AsyncMemory<int>.CreateAsync(() => (IRawMemory<int>)null!, _ => { }).AsTask());

            TrackingHeap? storage = null;
            await Assert.ThrowsAsync<InvalidOperationException>(() => AsyncMemory<int>.CreateAsync(() =>
            {
                storage = new TrackingHeap();
                storage.Resize(1);
                return storage;
            }).AsTask());
            Assert.Equal(1, storage!.DisposeCount);
            Assert.Equal(storage.OwnerThread, storage.DisposalThread);
        }

        [Fact(Timeout = 15000)]
        public async Task CleanupFailureIsSharedByRepeatedDisposals()
        {
            var error = new IOException("Injected disposal failure.");
            var cleanupCount = 0;
            var memory = await AsyncMemory<int>.CreateAsync(() => new TrackingMemory(), raw =>
            {
                ((TrackingMemory)raw).Dispose();
                Interlocked.Increment(ref cleanupCount);
                throw error;
            });
            await memory.GrowAsync(1).AsTask().WaitAsync(TestContext.Current.CancellationToken);
            var first = memory.DisposeAsync().AsTask();
            var second = memory.DisposeAsync().AsTask();
            Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => first));
            Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => second));
            Assert.Equal(1, cleanupCount);
            await Assert.ThrowsAsync<ObjectDisposedException>(() => memory.ReadAsync(0, 1).AsTask());
        }

        private sealed class TrackingHeap : HeapResizableDirectMemory
        {
            internal int OwnerThread { get; } = Environment.CurrentManagedThreadId;
            internal int DisposalThread { get; private set; }
            internal int DisposeCount { get; private set; }

            protected override void DisposePointer(IntPtr pointer, long usedCapacity)
            {
                DisposalThread = Environment.CurrentManagedThreadId;
                DisposeCount++;
                base.DisposePointer(pointer, usedCapacity);
            }
        }

        private sealed class TrackingMemory : IRawMemory<int>, IDisposable
        {
            private readonly HeapResizableDirectMemory _storage = new();
            private readonly IRawMemory<int> _memory;
            internal int OwnerThread { get; } = Environment.CurrentManagedThreadId;
            internal bool OwnerIsThreadPoolThread { get; } = Thread.CurrentThread.IsThreadPoolThread;
            internal List<int> Threads { get; } = new();
            internal List<string> Operations { get; } = new();
            internal Action? BeforeGrow { get; init; }
            internal int DisposeCount { get; private set; }

            internal TrackingMemory() => _memory = _storage.AsRawMemory<int>();

            public long Length { get { Touch("length"); return _memory.Length; } }
            public Span<int> AsSpan() { Touch("span"); return _memory.AsSpan(); }
            public Span<int> Slice(long start, int length) { Touch("slice"); return _memory.Slice(start, length); }
            public void GrowFilled(long count, int value) { Touch("grow"); BeforeGrow?.Invoke(); _memory.GrowFilled(count, value); }
            public void GrowZeroed(long count) { Touch("zero"); _memory.GrowZeroed(count); }
            public void GrowWith(long count, Func<long, int> factory) { Touch("factory"); _memory.GrowWith(count, factory); }
            public void GrowFrom(ReadOnlySpan<int> source) { Touch("append"); _memory.GrowFrom(source); }
            public void Shrink(long count) { Touch("shrink"); _memory.Shrink(count); }
            public void Truncate(long length) { Touch("truncate"); _memory.Truncate(length); }
            public void Clear() { Touch("clear"); _memory.Clear(); }
            public void Resize(long length, int fill) { Touch("resize"); _memory.Resize(length, fill); }
            public void Reserve(long additional) { Touch("reserve"); _memory.Reserve(additional); }
            public void ShrinkToFit() { Touch("fit"); _memory.ShrinkToFit(); }
            internal void Flush() => Touch("flush");
            public void Dispose() { Touch("dispose"); DisposeCount++; _storage.Dispose(); }

            private void Touch(string operation)
            {
                Threads.Add(Environment.CurrentManagedThreadId);
                Operations.Add(operation);
            }
        }
    }
}
