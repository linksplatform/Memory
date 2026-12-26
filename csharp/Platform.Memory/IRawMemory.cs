using System;

namespace Platform.Memory
{
    /// <summary>Provides typed access to the initialized elements of a fixed or resizable memory block.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    public interface IRawMemory<T> where T : unmanaged
    {
        /// <summary>Gets the number of initialized elements.</summary>
        long Length { get; }

        /// <summary>Views all initialized elements in native byte order.</summary>
        /// <returns>A writable span over the initialized elements.</returns>
        /// <exception cref="OverflowException">The length exceeds <see cref="int.MaxValue"/>. Use <see cref="Slice"/> to view a smaller range.</exception>
        Span<T> AsSpan();

        /// <summary>Views a range within the initialized elements.</summary>
        /// <param name="start">The zero-based element index. An empty view can start at <see cref="Length"/>.</param>
        /// <param name="length">The number of elements to view.</param>
        /// <returns>A writable span over the requested range.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The start or length is negative, or the range exceeds <see cref="Length"/>.</exception>
        Span<T> Slice(long start, int length);

        /// <summary>Appends <paramref name="count"/> copies of <paramref name="value"/>.</summary>
        /// <param name="count">The number of elements to append.</param>
        /// <param name="value">The value for each new element.</param>
        void GrowFilled(long count, T value);

        /// <summary>Appends elements with every new byte set to zero.</summary>
        /// <param name="count">The number of elements to append.</param>
        void GrowZeroed(long count);

        /// <summary>Appends elements produced by a factory in ascending index order.</summary>
        /// <param name="count">The number of elements to append.</param>
        /// <param name="factory">Receives the zero-based index of each new element in the resulting memory.</param>
        /// <remarks>If the factory throws, the initialized length stays unchanged. The reservation may already have grown.</remarks>
        void GrowWith(long count, Func<long, T> factory);

        /// <summary>Appends a copy of the source elements. The source may be a slice of this memory.</summary>
        /// <param name="source">The elements to append.</param>
        void GrowFrom(ReadOnlySpan<T> source);

        /// <summary>Removes elements from the end without reducing the reservation.</summary>
        /// <param name="count">The number of elements to remove.</param>
        /// <exception cref="ArgumentOutOfRangeException">The count is negative or exceeds <see cref="Length"/>.</exception>
        void Shrink(long count);

        /// <summary>Reduces the length to the specified number of elements if it is currently greater.</summary>
        /// <param name="length">The maximum number of elements to retain.</param>
        void Truncate(long length);

        /// <summary>Removes all elements without reducing the reservation.</summary>
        void Clear();

        /// <summary>Sets the length to the specified number of elements, filling any new elements.</summary>
        /// <param name="length">The desired number of elements.</param>
        /// <param name="fill">The value for each new element.</param>
        void Resize(long length, T fill);

        /// <summary>Reserves room beyond <see cref="Length"/> without adding elements.</summary>
        /// <param name="additional">The number of additional elements to make room for.</param>
        void Reserve(long additional);

        /// <summary>Releases unused storage when the backing allocation is resizable.</summary>
        void ShrinkToFit();
    }
}
