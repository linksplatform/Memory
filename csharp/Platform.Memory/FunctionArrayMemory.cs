using System;
using static System.Runtime.CompilerServices.Unsafe;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Computes each element on demand. Only the callbacks can retain writes.</para>
    /// <para>Вычисляет каждый элемент по запросу. Записи сохраняются только обработчиками.</para>
    /// </summary>
    /// <typeparam name="TElement">The element type.</typeparam>
    public sealed class FunctionArrayMemory<TElement> : IArrayMemory<TElement>
    {
        private readonly Func<long, TElement> _read;
        private readonly Action<long, TElement>? _write;

        /// <summary>Creates a read-only view that computes each element on demand.</summary>
        /// <param name="length">Number of elements whose total byte size fits in a long.</param>
        /// <param name="read">Called once per valid read, even for repeated indices.</param>
        public FunctionArrayMemory(long length, Func<long, TElement> read)
            : this(length, read, null)
        {
        }

        /// <summary>Creates an indexed view without allocating its logical contents.</summary>
        /// <param name="length">Number of elements whose total byte size fits in a long.</param>
        /// <param name="read">Called once per valid read, even for repeated indices.</param>
        /// <param name="write">Called once per valid write. Use null for read-only access.</param>
        public FunctionArrayMemory(long length, Func<long, TElement> read, Action<long, TElement>? write)
        {
            ArgumentNullException.ThrowIfNull(read);
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(length, long.MaxValue / SizeOf<TElement>());
            Length = length;
            _read = read;
            _write = write;
        }

        /// <inheritdoc/>
        public long Length { get; }

        /// <inheritdoc/>
        public long Size => Length * SizeOf<TElement>();

        /// <summary>Whether the view has a write callback.</summary>
        public bool CanWrite => _write is not null;

        /// <inheritdoc/>
        /// <exception cref="NotSupportedException">The view has no write callback.</exception>
        public TElement this[long index]
        {
            get
            {
                CheckIndex(index);
                return _read(index);
            }
            set
            {
                CheckIndex(index);
                if (_write is null)
                {
                    throw new NotSupportedException("The function array is read-only.");
                }
                _write(index, value);
            }
        }

        private void CheckIndex(long index)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);
        }
    }
}
