using System;
using System.Runtime.InteropServices;
using RuntimeUnsafe = System.Runtime.CompilerServices.Unsafe;

namespace Platform.Memory
{
    /// <summary>Exposes a writable resizable direct memory block as initialized unmanaged elements.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <remarks>
    /// The caller owns the backing memory and must keep it alive while using this adapter or a span.
    /// Reacquire spans after operations that change the length or reservation, including failed resize attempts.
    /// Synchronize access to the adapter, the backing memory, and its spans when any caller mutates them.
    /// A growth factory or reservation notification may inspect the existing elements and must leave the backing memory's length and reservation alone.
    /// </remarks>
    public sealed unsafe class RawMemory<T> : IRawMemory<T> where T : unmanaged
    {
        private static readonly int ElementSize = sizeof(T);
        private readonly IResizableDirectMemory _memory;

        /// <summary>Wraps a writable direct memory block whose used bytes contain whole elements.</summary>
        /// <param name="memory">The backing memory. Its used bytes are treated as already initialized.</param>
        /// <exception cref="ArgumentNullException"><paramref name="memory"/> is null.</exception>
        /// <exception cref="NotSupportedException"><paramref name="memory"/> is read-only.</exception>
        /// <exception cref="InvalidOperationException">The used byte count is not a multiple of the element size.</exception>
        public RawMemory(IResizableDirectMemory memory)
        {
            ArgumentNullException.ThrowIfNull(memory);
            _memory = memory;
            _ = GetUsedCapacity();
        }

        /// <inheritdoc/>
        public long Length => GetUsedCapacity() / ElementSize;

        /// <summary>Gets the number of whole elements that fit in the reservation.</summary>
        public long Capacity => _memory.ReservedCapacity / ElementSize;

        /// <summary>Gets the number of elements that fit without reallocating.</summary>
        public long SpareCapacity => Capacity - Length;

        /// <summary>Sets the reservation in elements, allowing backend page rounding.</summary>
        public void SetCapacity(long capacity)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(capacity);
            var bytes = GetGrowthEnd(0, capacity, nameof(capacity));
            var used = GetUsedCapacity();
            if (bytes < used)
            {
                throw new CapacityBelowUsedException(nameof(capacity), bytes, used);
            }
            if (_memory is ResizableDirectMemoryBase storage)
            {
                storage.SetCapacity(bytes);
            }
            else if (bytes != _memory.ReservedCapacity)
            {
                ResizableDirectMemoryExtensions.SetReservedCapacity(_memory, bytes);
            }
        }

        /// <summary>Makes room for additional elements without applying the built-in growth step.</summary>
        public void ReserveExact(long additional)
        {
            var (_, end) = GetGrowthRange(additional, nameof(additional));
            if (end > _memory.ReservedCapacity)
            {
                SetCapacity(end / ElementSize);
            }
        }

        /// <summary>Changes length using a factory for each new element.</summary>
        public void ResizeWith(long length, Func<long, T> factory)
        {
            ArgumentNullException.ThrowIfNull(factory);
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            var current = Length;
            if (length > current) { GrowWith(length - current, factory); }
            else { Truncate(length); }
        }

        /// <summary>Changes length with zero bytes for every new element.</summary>
        public void ResizeZeroed(long length)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            var current = Length;
            if (length > current) { GrowZeroed(length - current); }
            else { Truncate(length); }
        }

        /// <inheritdoc/>
        public Span<T> AsSpan()
        {
            var length = checked((int)Length);
            return new Span<T>((void*)_memory.Pointer, length);
        }

        /// <inheritdoc/>
        public Span<T> Slice(long start, int length)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(start);
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            var available = Length;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(start, available);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((long)length, available - start, nameof(length));
            return new Span<T>((byte*)_memory.Pointer + start * ElementSize, length);
        }

        /// <inheritdoc/>
        public void GrowFilled(long count, T value)
        {
            var (start, end) = GetGrowthRange(count, nameof(count));
            FillTail(start, end, value);
        }

        /// <inheritdoc/>
        public void GrowZeroed(long count)
        {
            var (start, end) = GetGrowthRange(count, nameof(count));
            if (start != end)
            {
                var tail = ReserveTail(start, end);
                if (_memory is FileMappedResizableDirectMemory)
                {
                    // Spare bytes can have been written through a raw pointer. Only dirty
                    // chunks containing stale data so zero-filled holes stay sparse.
                    var page = Environment.SystemPageSize;
                    var offset = start;
                    while (offset < end)
                    {
                        var size = (int)Math.Min(page - offset % page, end - offset);
                        var chunk = new Span<byte>(tail + (offset - start), size);
                        if (chunk.IndexOfAnyExcept((byte)0) >= 0) { chunk.Clear(); }
                        offset += size;
                    }
                }
                else
                {
                    NativeMemory.Clear(tail, (nuint)(end - start));
                }
                ResizableDirectMemoryExtensions.SetUsedCapacityWithinReservation(_memory, end);
            }
        }

        /// <inheritdoc/>
        public void GrowWith(long count, Func<long, T> factory)
        {
            ArgumentNullException.ThrowIfNull(factory);
            var (start, end) = GetGrowthRange(count, nameof(count));
            if (start == end)
            {
                return;
            }

            var tail = (T*)ReserveTail(start, end);
            var firstIndex = start / ElementSize;
            for (long offset = 0; offset < count; offset++)
            {
                var value = factory(firstIndex + offset);
                if (GetTail(start, end) != tail)
                {
                    throw new InvalidOperationException("The backing memory moved during initialization.");
                }
                tail[offset] = value;
            }
            ResizableDirectMemoryExtensions.SetUsedCapacityWithinReservation(_memory, end);
        }

        /// <inheritdoc/>
        public void GrowFrom(ReadOnlySpan<T> source)
        {
            var (start, end) = GetGrowthRange(source.Length, nameof(source));
            if (source.IsEmpty)
            {
                return;
            }

            // Save a byte offset for a source inside the reservation. Reserving can move or unmap it.
            var reserved = _memory.ReservedCapacity;
            var sourceOffset = reserved == 0 ? -1 : RuntimeUnsafe.ByteOffset(
                ref RuntimeUnsafe.AsRef<byte>((void*)_memory.Pointer),
                ref RuntimeUnsafe.As<T, byte>(ref MemoryMarshal.GetReference(source)));
            var aliased = sourceOffset >= 0 && sourceOffset < reserved;
            if (aliased && end - start > reserved - sourceOffset)
            {
                throw new ArgumentOutOfRangeException(nameof(source), "The source extends beyond the backing memory.");
            }

            var tail = ReserveTail(start, end);
            if (aliased)
            {
                source = new ReadOnlySpan<T>(tail - start + sourceOffset, source.Length);
            }
            source.CopyTo(new Span<T>(tail, source.Length));
            ResizableDirectMemoryExtensions.SetUsedCapacityWithinReservation(_memory, end);
        }

        /// <inheritdoc/>
        public void Shrink(long count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            var length = Length;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, length);
            _memory.Resize((length - count) * ElementSize);
        }

        /// <inheritdoc/>
        public void Truncate(long length)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            if (length < Length)
            {
                _memory.Resize(length * ElementSize);
            }
        }

        /// <inheritdoc/>
        public void Clear() => Truncate(0);

        /// <inheritdoc/>
        public void Resize(long length, T fill)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            var start = GetUsedCapacity();
            var current = start / ElementSize;
            if (length < current)
            {
                _memory.Resize(length * ElementSize);
            }
            else
            {
                FillTail(start, GetGrowthEnd(start, length - current, nameof(length)), fill);
            }
        }

        /// <inheritdoc/>
        public void Reserve(long additional)
        {
            var (start, end) = GetGrowthRange(additional, nameof(additional));
            _memory.Reserve(end - start);
        }

        /// <inheritdoc/>
        public void ShrinkToFit()
        {
            _ = GetUsedCapacity();
            _memory.ShrinkToFit();
        }

        private long GetUsedCapacity()
        {
            var used = _memory.UsedCapacity;
            if (_memory.IsReadOnly)
            {
                throw new NotSupportedException("The memory is read-only.");
            }
            if (used % ElementSize != 0)
            {
                throw new InvalidOperationException("The used capacity must be a multiple of the element size.");
            }
            return used;
        }

        private (long Start, long End) GetGrowthRange(long count, string parameterName)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count, parameterName);
            var start = GetUsedCapacity();
            return (start, GetGrowthEnd(start, count, parameterName));
        }

        private static long GetGrowthEnd(long start, long count, string parameterName)
        {
            if (count > ((long)nint.MaxValue - start) / ElementSize)
            {
                throw new CapacityOverflowException(parameterName, count);
            }
            return start + count * ElementSize;
        }

        private byte* ReserveTail(long start, long end)
        {
            _memory.Reserve(end - start);
            return GetTail(start, end);
        }

        private byte* GetTail(long start, long end)
        {
            if (GetUsedCapacity() != start || _memory.ReservedCapacity < end)
            {
                throw new InvalidOperationException("The backing memory changed during growth.");
            }
            return (byte*)_memory.Pointer + start;
        }

        private void FillTail(long start, long end, T value)
        {
            if (start == end)
            {
                return;
            }

            var tail = (T*)ReserveTail(start, end);
            long remaining = (end - start) / ElementSize;
            while (remaining > 0)
            {
                var length = (int)Math.Min(remaining, int.MaxValue);
                new Span<T>(tail, length).Fill(value);
                tail += length;
                remaining -= length;
            }
            ResizableDirectMemoryExtensions.SetUsedCapacityWithinReservation(_memory, end);
        }
    }
}
