using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Platform.Memory
{
    /// <summary>Serializes typed memory operations on one dedicated I/O thread.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <remarks>
    /// The factory, memory access, and cleanup run on the same thread. Do not retain or use the
    /// backing memory outside this instance. Requests execute in channel order; concurrent callers
    /// must coordinate when they require a particular order. Read results are independent copies.
    /// Dispose asynchronously to drain accepted requests and release the backing memory.
    /// </remarks>
    public sealed class AsyncMemory<T> : IAsyncDisposable where T : unmanaged
    {
        private readonly Channel<IRequest> _requests = Channel.CreateUnbounded<IRequest>(
            new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false });
        private readonly TaskCompletionSource<AsyncMemory<T>> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private AsyncMemory(Func<OwnedMemory> factory)
        {
            var thread = new Thread(() => Run(factory)) { IsBackground = true, Name = "Platform.Memory I/O" };
            thread.Start();
        }

        /// <summary>Allocates or maps writable backing storage on a dedicated thread and takes ownership of it.</summary>
        /// <param name="memoryFactory">Creates the backing storage. It must not publish the storage to other callers.</param>
        /// <returns>The initialized asynchronous memory, or the factory or typed-adapter error.</returns>
        /// <remarks>
        /// File mappings use their synchronous view flush for <see cref="FlushAsync"/>. Other storage
        /// treats flushing as a no-op. Disposal follows the backing storage's durability settings.
        /// A failed typed-adapter construction disposes the storage on the I/O thread.
        /// </remarks>
        [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
            Justification = "The asynchronous factory constructs the enclosing element-specific type.")]
        public static ValueTask<AsyncMemory<T>> CreateAsync(Func<IResizableDirectMemory> memoryFactory)
        {
            ArgumentNullException.ThrowIfNull(memoryFactory);
            return Start(() =>
            {
                var storage = memoryFactory() ?? throw new InvalidOperationException("The memory factory returned null.");
                try
                {
                    return new OwnedMemory(storage.AsRawMemory<T>(),
                        () => { if (storage is FileMappedResizableDirectMemory mapped) { mapped.Flush(); } },
                        () => { if (storage is FileMappedResizableDirectMemory mapped) { mapped.Sync(); } },
                        storage.Dispose);
                }
                catch (Exception initializationError)
                {
                    try
                    {
                        storage.Dispose();
                    }
                    catch (Exception disposalError)
                    {
                        throw new AggregateException(initializationError, disposalError);
                    }
                    throw;
                }
            });
        }

        /// <summary>Creates a custom typed backend on a dedicated thread with explicit cleanup and no flushing.</summary>
        /// <param name="memoryFactory">Creates the exclusively owned typed backend.</param>
        /// <param name="dispose">Releases the backend and its backing storage on the I/O thread.</param>
        /// <returns>The initialized asynchronous memory, or the factory error.</returns>
        [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
            Justification = "The asynchronous factory constructs the enclosing element-specific type.")]
        public static ValueTask<AsyncMemory<T>> CreateAsync(Func<IRawMemory<T>> memoryFactory,
            Action<IRawMemory<T>> dispose) => CreateAsync(memoryFactory, dispose, null);

        /// <summary>Creates a custom typed backend on a dedicated thread with explicit cleanup and flushing.</summary>
        /// <param name="memoryFactory">Creates the exclusively owned typed backend.</param>
        /// <param name="dispose">Releases the backend and its backing storage on the I/O thread.</param>
        /// <param name="flush">Flushes the backend on the I/O thread, or null for a no-op.</param>
        /// <returns>The initialized asynchronous memory, or the factory error.</returns>
        [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
            Justification = "The asynchronous factory constructs the enclosing element-specific type.")]
        public static ValueTask<AsyncMemory<T>> CreateAsync(Func<IRawMemory<T>> memoryFactory,
            Action<IRawMemory<T>> dispose, Action<IRawMemory<T>>? flush)
        {
            ArgumentNullException.ThrowIfNull(memoryFactory);
            ArgumentNullException.ThrowIfNull(dispose);
            return Start(() =>
            {
                var memory = memoryFactory() ?? throw new InvalidOperationException("The memory factory returned null.");
                return new OwnedMemory(memory, () => flush?.Invoke(memory), () => flush?.Invoke(memory), () => dispose(memory));
            });
        }

        /// <summary>Gets the number of initialized elements on the I/O thread.</summary>
        /// <returns>The initialized element count.</returns>
        public ValueTask<long> GetLengthAsync() => new(Enqueue(owner => owner.Memory.Length));

        /// <summary>Copies an initialized element range on the I/O thread.</summary>
        /// <param name="start">The zero-based element index.</param>
        /// <param name="count">The number of elements to copy.</param>
        /// <returns>An independent managed array containing the requested elements.</returns>
        public ValueTask<T[]> ReadAsync(long start, int count) =>
            new(Enqueue(owner => owner.Memory.Slice(start, count).ToArray()));

        /// <summary>Copies elements into an initialized range on the I/O thread.</summary>
        /// <param name="start">The zero-based element index.</param>
        /// <param name="source">The elements to write. Keep this buffer alive and unchanged until completion.</param>
        /// <returns>Completion of the write.</returns>
        /// <remarks>This operation does not grow the memory. The source must not alias the backing storage.</remarks>
        public ValueTask WriteAsync(long start, ReadOnlyMemory<T> source) =>
            Execute(owner => source.Span.CopyTo(owner.Memory.Slice(start, source.Length)));

        /// <summary>Appends elements initialized to their default value on the I/O thread.</summary>
        /// <param name="count">The number of elements to append.</param>
        /// <returns>Completion of the growth.</returns>
        public ValueTask GrowAsync(long count) => GrowAsync(count, default);

        /// <summary>Appends initialized elements on the I/O thread.</summary>
        /// <param name="count">The number of elements to append.</param>
        /// <param name="fill">The value for each new element.</param>
        /// <returns>Completion of the growth.</returns>
        public ValueTask GrowAsync(long count, T fill) =>
            Execute(owner => owner.Memory.GrowFilled(count, fill));

        /// <summary>Changes the initialized length, initializing new elements to their default value.</summary>
        /// <param name="length">The desired number of initialized elements.</param>
        /// <returns>Completion of the resize.</returns>
        public ValueTask ResizeAsync(long length) => ResizeAsync(length, default);

        /// <summary>Changes the initialized length, filling new elements and retaining spare capacity.</summary>
        /// <param name="length">The desired number of initialized elements.</param>
        /// <param name="fill">The value for each new element.</param>
        /// <returns>Completion of the resize.</returns>
        public ValueTask ResizeAsync(long length, T fill) =>
            Execute(owner => owner.Memory.Resize(length, fill));

        /// <summary>Reserves room beyond the initialized length without adding elements.</summary>
        /// <param name="additional">The number of additional elements to reserve.</param>
        /// <returns>Completion of the reservation.</returns>
        public ValueTask ReserveAsync(long additional) => Execute(owner => owner.Memory.Reserve(additional));

        /// <summary>Releases unused reservation on the I/O thread.</summary>
        /// <returns>Completion of the reservation change.</returns>
        public ValueTask ShrinkToFitAsync() => Execute(owner => owner.Memory.ShrinkToFit());

        /// <summary>Runs a synchronous operation on the owning worker and returns its independent result.</summary>
        /// <remarks>Do not retain the memory or its views, dispose it, or wait on this worker from the operation.</remarks>
        public ValueTask<TResult> WithAsync<TResult>(Func<IRawMemory<T>, TResult> operation)
        {
            ArgumentNullException.ThrowIfNull(operation);
            return new(Enqueue(owner => operation(owner.Memory)));
        }

        /// <summary>Appends the given count of zeroed elements on the I/O thread.</summary>
        public ValueTask GrowZeroedAsync(long count) => Execute(owner => owner.Memory.GrowZeroed(count));

        /// <summary>Removes the given number of elements from the end on the I/O thread.</summary>
        public ValueTask ShrinkAsync(long count) => Execute(owner => owner.Memory.Shrink(count));

        /// <summary>Synchronizes a file mapping and its file, or calls the custom backend's flush callback.</summary>
        public ValueTask SyncAsync() => Execute(owner => owner.Sync());

        /// <summary>Flushes the backing memory on the I/O thread after earlier requests.</summary>
        /// <returns>Completion of the flush, including any backing I/O error.</returns>
        /// <remarks>A file view flush has the same durability semantics as <see cref="FileMappedResizableDirectMemory.Flush()"/>.</remarks>
        public ValueTask FlushAsync() => Execute(owner => owner.Flush());

        /// <summary>Rejects new requests, completes accepted requests, and releases storage on the I/O thread.</summary>
        /// <returns>Completion of cleanup, including any disposal error. Repeated calls share the same result.</returns>
        public ValueTask DisposeAsync()
        {
            _requests.Writer.TryComplete();
            return new ValueTask(_disposed.Task);
        }

        private static ValueTask<AsyncMemory<T>> Start(Func<OwnedMemory> factory)
        {
            var memory = new AsyncMemory<T>(factory);
            return new ValueTask<AsyncMemory<T>>(memory._ready.Task);
        }

        private Task<TResult> Enqueue<TResult>(Func<OwnedMemory, TResult> operation)
        {
            var request = new Request<TResult>(operation);
            if (!_requests.Writer.TryWrite(request))
            {
                request.Fail(new ObjectDisposedException(nameof(AsyncMemory<T>)));
            }
            return request.Result.Task;
        }

        private ValueTask Execute(Action<OwnedMemory> operation) => new(Enqueue(owner =>
        {
            operation(owner);
            return true;
        }));

        private void Run(Func<OwnedMemory> factory)
        {
            OwnedMemory? owner = null;
            Exception? error = null;
            try
            {
                owner = factory();
                _ready.SetResult(this);
                while (_requests.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
                {
                    while (_requests.Reader.TryRead(out var request))
                    {
                        request.Execute(owner);
                    }
                }
            }
            catch (Exception failure)
            {
                error = failure;
                _ready.TrySetException(failure);
                _requests.Writer.TryComplete();
                while (_requests.Reader.TryRead(out var request))
                {
                    request.Fail(failure);
                }
            }
            finally
            {
                try
                {
                    owner?.Dispose();
                }
                catch (Exception failure)
                {
                    error = error is null ? failure : new AggregateException(error, failure);
                }
                if (error is null || owner is null)
                {
                    _disposed.SetResult();
                }
                else
                {
                    _disposed.SetException(error);
                }
            }
        }

        private sealed record OwnedMemory(IRawMemory<T> Memory, Action Flush, Action Sync, Action Dispose);

        private interface IRequest
        {
            void Execute(OwnedMemory owner);
            void Fail(Exception error);
        }

        private sealed class Request<TResult>(Func<OwnedMemory, TResult> operation) : IRequest
        {
            internal TaskCompletionSource<TResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public void Execute(OwnedMemory owner)
            {
                try
                {
                    Result.SetResult(operation(owner));
                }
                catch (Exception error)
                {
                    Fail(error);
                }
            }

            public void Fail(Exception error) => Result.SetException(error);
        }
    }
}
