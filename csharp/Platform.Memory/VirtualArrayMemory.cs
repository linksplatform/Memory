using System;

namespace Platform.Memory
{
    /// <summary>Owns a fixed-length, initially zero-filled array in anonymous virtual memory.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    public sealed unsafe class VirtualArrayMemory<T> : IArrayMemory<T>, IDisposable where T : unmanaged
    {
        private readonly VirtualResizableDirectMemory _memory;

        /// <summary>Creates an anonymous array of the specified length.</summary>
        /// <param name="length">The number of elements.</param>
        /// <param name="mapper">The anonymous mapping backend, or null to use <see cref="NativeMapper"/>.</param>
        public VirtualArrayMemory(long length, IVirtualMemoryMapper? mapper = null)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            if (length > (long)nint.MaxValue / sizeof(T))
            {
                throw new CapacityOverflowException(nameof(length), length);
            }

            var bytes = length * sizeof(T);
            _memory = new VirtualResizableDirectMemory(bytes, bytes == 0 ? null : bytes, mapper);
            _memory.Resize(bytes);
        }

        /// <inheritdoc/>
        public long Size => _memory.Size;

        /// <inheritdoc/>
        public long Length => Size / sizeof(T);

        /// <inheritdoc/>
        public T this[long index]
        {
            get => *ElementAddress(index);
            set => *ElementAddress(index) = value;
        }

        /// <summary>Gets a span over the array. Use the span only while the array is alive.</summary>
        public Span<T> AsSpan() => new((void*)_memory.Pointer, checked((int)Length));

        /// <inheritdoc/>
        public void Dispose() => _memory.Dispose();

        private T* ElementAddress(long index)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);
            return (T*)_memory.Pointer + index;
        }
    }
}
