using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace Platform.Memory
{
    /// <summary>Pins an array for shared, zero-copy direct access until disposal.</summary>
    /// <remarks>Keep the adapter alive throughout pointer use and dispose it promptly.</remarks>
    public sealed class ArrayMemoryAsDirectMemoryAdapter<TElement> : IDirectMemory
        where TElement : unmanaged
    {
        private MemoryHandle _pin;
        private bool _disposed;

        /// <summary>Pins the storage without taking ownership of the source.</summary>
        public ArrayMemoryAsDirectMemoryAdapter(ArrayMemory<TElement> arrayMemory)
        {
            ArgumentNullException.ThrowIfNull(arrayMemory);
            Size = arrayMemory.Size;
            if (Size != 0)
            {
                _pin = arrayMemory.Buffer.Pin();
            }
        }

        /// <summary>Releases an abandoned pin.</summary>
        ~ArrayMemoryAsDirectMemoryAdapter() => _pin.Dispose();

        /// <inheritdoc/>
        public long Size { get; }

        /// <inheritdoc/>
        [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Implements IDirectMemory.Pointer.")]
        public unsafe IntPtr Pointer
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return (IntPtr)_pin.Pointer;
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _pin.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
