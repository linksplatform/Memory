using System;
using System.Runtime.CompilerServices;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Represents a memory block interface with access via indexer.</para>
    /// <para>Представляет интерфейс блока памяти с доступом через индексатор.</para>
    /// </summary>
    /// <typeparam name="TElement"><para>Element type.</para><para>Тип элемента.</para></typeparam>
    public interface IArrayMemory<TElement> : IMemory
    {
        /// <summary>
        /// <para>Gets the number of complete elements available for indexed reads.</para>
        /// <para>Возвращает количество полных элементов, доступных для чтения через индексатор.</para>
        /// </summary>
        long Length
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get;
        }

        /// <summary>
        /// <para>Gets or sets the element at the specified index.</para>
        /// <para>Возвращает или устанавливает элемент по указанному индексу.</para>
        /// </summary>
        /// <param name="index"><para>The index of the element to get or set.</para><para>Индекс элемента, который нужно получить или установить.</para></param>
        /// <exception cref="ArgumentOutOfRangeException"><para>On read, <paramref name="index"/> is negative or greater than or equal to <see cref="Length"/>.</para><para>При чтении <paramref name="index"/> отрицателен или больше либо равен <see cref="Length"/>.</para></exception>
        TElement this[long index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set;
        }
    }
}
