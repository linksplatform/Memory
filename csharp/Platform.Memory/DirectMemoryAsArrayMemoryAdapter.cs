using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Platform.Disposables;
using Platform.Exceptions;
using Platform.Unsafe;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Represents adapter to a memory block with access via indexer.</para>
    /// <para>Представляет адаптер к блоку памяти с доступом через индексатор.</para>
    /// </summary>
    /// <typeparam name="TElement"><para>Element type.</para><para>Тип элемента.</para></typeparam>
    public class DirectMemoryAsArrayMemoryAdapter<TElement> : DisposableBase, IArrayMemory<TElement>, IDirectMemory
        where TElement : struct
    {
        #region Fields
        private readonly IDirectMemory _memory;

        #endregion

        #region Properties

        /// <inheritdoc/>
        public bool IsReadOnly => _memory.IsReadOnly;

        /// <summary>
        /// <para>Gets the size in bytes reported by the underlying direct memory.</para>
        /// <para>Возвращает размер в байтах, сообщаемый блоком памяти с прямым доступом.</para>
        /// </summary>
        public long Size
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _memory.Size;
        }

        /// <inheritdoc/>
        public long Length
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Size / Structure<TElement>.Size;
        }

        /// <inheritdoc/>
        [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Implements the existing IDirectMemory.Pointer property.")]
        public IntPtr Pointer
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _memory.Pointer;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// <para>When writing, the caller must supply an index within the allocated bounds of the underlying memory.</para>
        /// <para>При записи вызывающий код должен передать индекс в пределах выделенного блока памяти.</para>
        /// </remarks>
        public TElement this[long index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);
                return Pointer.ReadElementValue<TElement>(index);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set
            {
                if (IsReadOnly)
                {
                    throw new NotSupportedException("The memory is read-only.");
                }
                Pointer.WriteElementValue(index, value);
            }
        }

        #endregion

        #region DisposableBase Properties

        /// <inheritdoc/>
        protected override string ObjectName
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => $"Array as memory block at '{Pointer}' address.";
        }

        #endregion

        #region Constructors

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="DirectMemoryAsArrayMemoryAdapter{TElement}"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="DirectMemoryAsArrayMemoryAdapter{TElement}"/>.</para>
        /// </summary>
        /// <param name="memory">
        /// <para>The direct memory to wrap. Its size must be a multiple of the element size.</para>
        /// <para>Блок памяти с прямым доступом. Его размер должен быть кратен размеру элемента.</para>
        /// </param>
        /// <remarks>
        /// <para>Disposing the adapter also disposes the underlying memory.</para>
        /// <para>При высвобождении адаптера также высвобождается блок памяти.</para>
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public DirectMemoryAsArrayMemoryAdapter(IDirectMemory memory)
        {
            Ensure.Always.ArgumentNotNull(memory, nameof(memory));
            Ensure.Always.ArgumentMeetsCriteria(memory, m => (m.Size % Structure<TElement>.Size) == 0, nameof(memory), "Memory is not aligned to element size.");
            _memory = memory;
        }

        #endregion

        #region DisposableBase Methods

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void Dispose(bool manual, bool wasDisposed)
        {
            if (!wasDisposed)
            {
                _memory.DisposeIfPossible();
            }
        }

        #endregion
    }
}
