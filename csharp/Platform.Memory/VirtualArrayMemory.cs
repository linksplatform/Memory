using System;

namespace Platform.Memory
{
    /// <summary>Owns a fixed-capacity array in anonymous virtual memory.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    public sealed unsafe class VirtualArrayMemory<T> : IArrayMemory<T>, IDisposable where T : unmanaged
    {
        private readonly VirtualResizableDirectMemory _memory;
        private readonly RawMemory<T> _elements;

        /// <summary>Creates an anonymous array of the specified length.</summary>
        /// <param name="length">The number of elements.</param>
        public VirtualArrayMemory(long length) : this(length, length) { }

        /// <summary>Creates a fixed-capacity array with the specified number of zero-filled elements.</summary>
        /// <param name="capacity">The maximum number of elements.</param>
        /// <param name="initialLength">The initial logical length in elements.</param>
        public VirtualArrayMemory(long capacity, long initialLength) : this(capacity, initialLength, null) { }

        /// <summary>Creates a fixed-capacity array with the specified number of zero-filled elements.</summary>
        /// <param name="capacity">The maximum number of elements.</param>
        /// <param name="initialLength">The initial logical length in elements.</param>
        /// <param name="mapper">The anonymous mapping backend, or null to use <see cref="NativeMapper"/>.</param>
        public VirtualArrayMemory(long capacity, long initialLength, IVirtualMemoryMapper? mapper)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(capacity);
            ArgumentOutOfRangeException.ThrowIfNegative(initialLength);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(initialLength, capacity);
            if (capacity > (long)nint.MaxValue / sizeof(T))
            {
                throw new CapacityOverflowException(nameof(capacity), capacity);
            }

            Capacity = capacity;
            var bytes = capacity * sizeof(T);
            _memory = new VirtualResizableDirectMemory(bytes, bytes == 0 ? null : bytes, mapper);
            _memory.Resize(initialLength * sizeof(T));
            _elements = new RawMemory<T>(_memory);
        }

        /// <summary>Gets the fixed capacity in elements.</summary>
        public long Capacity { get; }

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

        /// <summary>Gets a span over the used elements. Reacquire it after resizing and release it before disposal.</summary>
        public Span<T> AsSpan() => _elements.AsSpan();

        /// <summary>Changes the logical length within the fixed capacity and fills newly used elements.</summary>
        /// <param name="length">The desired logical length in elements.</param>
        public void Resize(long length) => Resize(length, default);

        /// <summary>Changes the logical length within the fixed capacity and fills newly used elements.</summary>
        /// <param name="length">The desired logical length in elements.</param>
        /// <param name="fill">The value for new elements.</param>
        public void Resize(long length, T fill)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Capacity);
            _elements.Resize(length, fill);
        }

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
