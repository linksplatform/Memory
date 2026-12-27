using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace Platform.Memory
{
    /// <summary>Pins an array for shared, zero-copy direct access until disposal.</summary>
    /// <remarks>Keep the adapter alive throughout pointer use and dispose it promptly.</remarks>
    public sealed class ArrayMemoryAsDirectMemoryAdapter<TElement> : IFixedDirectMemory
        where TElement : unmanaged
    {
        private MemoryHandle _pin;
        private int _disposed;

        /// <summary>Pins the storage without taking ownership of the source.</summary>
        public ArrayMemoryAsDirectMemoryAdapter(ArrayMemory<TElement> arrayMemory)
            : this((arrayMemory ?? throw new ArgumentNullException(nameof(arrayMemory))).Buffer) { }

        /// <summary>Pins a caller-owned buffer or slice for the lifetime of this view.</summary>
        public unsafe ArrayMemoryAsDirectMemoryAdapter(System.Memory<TElement> buffer)
        {
            Size = (long)buffer.Length * sizeof(TElement);
            if (Size != 0)
            {
                _pin = buffer.Pin();
                if (_pin.Pointer == null)
                {
                    _pin.Dispose();
                    _pin = default;
                    throw new NotSupportedException("The buffer does not support pinning.");
                }
            }
        }

        /// <summary>Releases an abandoned pin.</summary>
        ~ArrayMemoryAsDirectMemoryAdapter() => _pin.Dispose();

        /// <inheritdoc/>
        public long Size { get; }

        /// <inheritdoc/>
        public long Capacity
        {
            get
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
                return Size;
            }
        }

        /// <inheritdoc/>
        [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Implements IDirectMemory.Pointer.")]
        public unsafe IntPtr Pointer
        {
            get
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
                return (IntPtr)_pin.Pointer;
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }
            _pin.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
