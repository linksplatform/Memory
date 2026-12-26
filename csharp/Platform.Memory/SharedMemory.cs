using System;
using System.Threading;

namespace Platform.Memory
{
    /// <summary>Provides synchronized, callback-based access to initialized unmanaged elements.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <remarks>
    /// Share one wrapper between all callers of the backing memory. The caller owns the backing
    /// storage and must keep it alive and avoid accessing it directly while this wrapper is in use.
    /// Callbacks run synchronously under the lock and must not call this wrapper again, including
    /// from growth factories or backing-memory event handlers. Recursive calls throw
    /// <see cref="LockRecursionException"/>. Exceptions release the lock; writes already made are not rolled back.
    /// Spans are valid only inside their callback. Do not retain addresses obtained using unsafe code.
    /// </remarks>
    public sealed class SharedMemory<T> : IDisposable where T : unmanaged
    {
        private readonly IRawMemory<T> _memory;
        private readonly ReaderWriterLockSlim _lock = new(LockRecursionPolicy.NoRecursion);

        /// <summary>Wraps a typed memory with a reader/writer lock.</summary>
        /// <param name="memory">The initialized memory. Ownership stays with the caller.</param>
        /// <exception cref="ArgumentNullException"><paramref name="memory"/> is null.</exception>
        public SharedMemory(IRawMemory<T> memory)
        {
            ArgumentNullException.ThrowIfNull(memory);
            _memory = memory;
        }

        /// <summary>Gets the initialized element count under a read lock.</summary>
        public long Length
        {
            get
            {
                _lock.EnterReadLock();
                try
                {
                    return _memory.Length;
                }
                finally
                {
                    _lock.ExitReadLock();
                }
            }
        }

        /// <summary>Reads all initialized elements while preventing writes and resizing.</summary>
        /// <typeparam name="TResult">The result type, which cannot be a span or other ref struct.</typeparam>
        /// <param name="reader">A synchronous callback receiving a read-only view.</param>
        /// <returns>The callback result.</returns>
        /// <exception cref="OverflowException">The length exceeds <see cref="int.MaxValue"/>. Use the range overload.</exception>
        public TResult Read<TResult>(Func<ReadOnlySpan<T>, TResult> reader)
        {
            ArgumentNullException.ThrowIfNull(reader);
            _lock.EnterReadLock();
            try
            {
                return reader(_memory.AsSpan());
            }
            finally
            {
                _lock.ExitReadLock();
            }
        }

        /// <summary>Reads a range of initialized elements while preventing writes and resizing.</summary>
        /// <typeparam name="TResult">The result type, which cannot be a span or other ref struct.</typeparam>
        /// <param name="start">The zero-based element index.</param>
        /// <param name="length">The number of elements to view.</param>
        /// <param name="reader">A synchronous callback receiving a read-only view.</param>
        /// <returns>The callback result.</returns>
        public TResult Read<TResult>(long start, int length, Func<ReadOnlySpan<T>, TResult> reader)
        {
            ArgumentNullException.ThrowIfNull(reader);
            _lock.EnterReadLock();
            try
            {
                return reader(_memory.Slice(start, length));
            }
            finally
            {
                _lock.ExitReadLock();
            }
        }

        /// <summary>Invokes a reader if the read lock is immediately available. Returns whether it ran.</summary>
        public bool TryRead(Action<ReadOnlySpan<T>> reader)
        {
            ArgumentNullException.ThrowIfNull(reader);
            if (!_lock.TryEnterReadLock(0)) { return false; }
            try { reader(_memory.AsSpan()); }
            finally { _lock.ExitReadLock(); }
            return true;
        }

        /// <summary>Invokes a writer if the write lock is immediately available. Returns whether it ran.</summary>
        public bool TryWrite(Action<Span<T>> writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            if (!_lock.TryEnterWriteLock(0)) { return false; }
            try { writer(_memory.AsSpan()); }
            finally { _lock.ExitWriteLock(); }
            return true;
        }

        /// <summary>Writes initialized elements while excluding all other access through this wrapper.</summary>
        /// <param name="writer">A synchronous callback receiving a writable view.</param>
        /// <exception cref="OverflowException">The length exceeds <see cref="int.MaxValue"/>. Use the range overload.</exception>
        public void Write(Action<Span<T>> writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            _lock.EnterWriteLock();
            try
            {
                writer(_memory.AsSpan());
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>Writes an initialized range while excluding all other access through this wrapper.</summary>
        /// <param name="start">The zero-based element index.</param>
        /// <param name="length">The number of elements to view.</param>
        /// <param name="writer">A synchronous callback receiving a writable view.</param>
        public void Write(long start, int length, Action<Span<T>> writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            _lock.EnterWriteLock();
            try
            {
                writer(_memory.Slice(start, length));
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>Appends copies of a value under the write lock.</summary>
        /// <param name="count">The number of elements to append.</param>
        /// <param name="value">The value for each new element.</param>
        public void GrowFilled(long count, T value) => Mutate((count, value), static (memory, state) => memory.GrowFilled(state.count, state.value));

        /// <summary>Appends zeroed elements under the write lock.</summary>
        /// <param name="count">The number of elements to append.</param>
        public void GrowZeroed(long count) => Mutate(count, static (memory, value) => memory.GrowZeroed(value));

        /// <summary>Appends factory-produced elements under the write lock.</summary>
        /// <param name="count">The number of elements to append.</param>
        /// <param name="factory">Receives the absolute element index. It must not reenter this wrapper.</param>
        /// <remarks>The backing memory defines initialization failure behavior.</remarks>
        public void GrowWith(long count, Func<long, T> factory) => Mutate((count, factory), static (memory, state) => memory.GrowWith(state.count, state.factory));

        /// <summary>Appends a copy of the supplied elements under the write lock.</summary>
        /// <param name="source">The source, which the caller must keep stable for the duration of this call.</param>
        public void GrowFrom(ReadOnlySpan<T> source)
        {
            _lock.EnterWriteLock();
            try
            {
                _memory.GrowFrom(source);
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        /// <summary>Removes elements from the end under the write lock.</summary>
        /// <param name="count">The number of elements to remove.</param>
        public void Shrink(long count) => Mutate(count, static (memory, value) => memory.Shrink(value));

        /// <summary>Limits the initialized length under the write lock.</summary>
        /// <param name="length">The maximum number of elements to retain.</param>
        public void Truncate(long length) => Mutate(length, static (memory, value) => memory.Truncate(value));

        /// <summary>Removes all elements under the write lock.</summary>
        public void Clear() => Mutate(0, static (memory, _) => memory.Clear());

        /// <summary>Changes the initialized length under the write lock, filling new elements.</summary>
        /// <param name="length">The desired number of elements.</param>
        /// <param name="fill">The value for each new element.</param>
        public void Resize(long length, T fill) => Mutate((length, fill), static (memory, state) => memory.Resize(state.length, state.fill));

        /// <summary>Reserves room beyond the initialized length under the write lock.</summary>
        /// <param name="additional">The additional element count.</param>
        public void Reserve(long additional) => Mutate(additional, static (memory, value) => memory.Reserve(value));

        /// <summary>Releases unused reservation under the write lock.</summary>
        public void ShrinkToFit() => Mutate(0, static (memory, _) => memory.ShrinkToFit());

        /// <summary>Releases the synchronization resources without disposing the backing storage.</summary>
        /// <remarks>Call only after all users have finished. Disposal must not run concurrently with any other call.</remarks>
        public void Dispose() => _lock.Dispose();

        private void Mutate<TState>(TState state, Action<IRawMemory<T>, TState> action)
        {
            _lock.EnterWriteLock();
            try
            {
                action(_memory, state);
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }
    }
}
