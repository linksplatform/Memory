using System;
using System.Diagnostics.CodeAnalysis;

namespace Platform.Memory
{
    /// <summary>Provides a pinned snapshot of the complete elements of any array memory.</summary>
    /// <remarks>
    /// Keep the source alive and exclusively borrowed until disposal. Writable snapshots
    /// replace all source elements on explicit synchronization and disposal. A failed
    /// write may leave a partially updated source. Finalization never writes to the source.
    /// </remarks>
    public sealed class ArrayMemoryAsDirectMemoryAdapterGeneral<TElement> : IDirectMemory
        where TElement : unmanaged
    {
        private readonly IArrayMemory<TElement> _source;
        private readonly ArrayMemory<TElement> _snapshot;
        private readonly ArrayMemoryAsDirectMemoryAdapter<TElement> _view;
        private bool _disposed;

        /// <summary>Copies the source once. Read-only snapshots never write back.</summary>
        public ArrayMemoryAsDirectMemoryAdapterGeneral(IArrayMemory<TElement> arrayMemory, bool isReadOnly = false)
        {
            ArgumentNullException.ThrowIfNull(arrayMemory);
            _source = arrayMemory;
            IsReadOnly = isReadOnly || arrayMemory is IDirectMemory { IsReadOnly: true };
            var length = arrayMemory.Length;
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(length, (long)Array.MaxLength);
            _snapshot = new ArrayMemory<TElement>(length);
            for (long i = 0; i < length; i++)
            {
                _snapshot[i] = arrayMemory[i];
            }
            _view = new ArrayMemoryAsDirectMemoryAdapter<TElement>(_snapshot);
        }

        /// <inheritdoc/>
        public bool IsReadOnly { get; }

        /// <inheritdoc/>
        public long Size => _view.Size;

        /// <inheritdoc/>
        [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Implements IDirectMemory.Pointer.")]
        public IntPtr Pointer => _view.Pointer;

        /// <summary>Copies the snapshot back unless read-only. Rejects a changed source length.</summary>
        public void SyncToArrayMemory()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (IsReadOnly)
            {
                return;
            }
            if (_source.Length != _snapshot.Length)
            {
                throw new InvalidOperationException("The source length changed while the snapshot was in use.");
            }
            for (long i = 0; i < _snapshot.Length; i++)
            {
                _source[i] = _snapshot[i];
            }
        }

        /// <summary>Writes back a writable snapshot and releases its pin even if writing fails.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            try
            {
                SyncToArrayMemory();
            }
            finally
            {
                _disposed = true;
                _view.Dispose();
            }
        }
    }
}
