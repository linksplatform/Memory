using System;
using System.Runtime.CompilerServices;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Represents a resizable memory block interface with direct access (via unmanaged pointers).</para>
    /// <para>Представляет интерфейс блока памяти c изменяемым размером и прямым доступом (через неуправляемые указатели).</para>
    /// </summary>
    public interface IResizableDirectMemory : IDirectMemory
    {
        /// <summary>
        /// <para>Occurs when a successful change to <see cref="ReservedCapacity"/> changes the pointer. The arguments are the old and new addresses.</para>
        /// <para>Возникает, когда успешное изменение <see cref="ReservedCapacity"/> меняет указатель. Аргументы содержат старый и новый адреса.</para>
        /// </summary>
        /// <remarks>
        /// <para>The new reservation is already in effect when the event runs. Treat the old address only as a value for comparison.</para>
        /// <para>К моменту события новая ёмкость уже установлена. Старый адрес можно использовать только для сравнения.</para>
        /// </remarks>
        event Action<IntPtr, IntPtr>? PointerChanged;

        /// <summary>
        /// <para>Occurs after a successful change to <see cref="ReservedCapacity"/>, with the old and new reserved capacities in bytes.</para>
        /// <para>Возникает после успешного изменения <see cref="ReservedCapacity"/> и передаёт старую и новую зарезервированные ёмкости в байтах.</para>
        /// </summary>
        /// <remarks>
        /// <para>When both events occur, <see cref="PointerChanged"/> runs first.</para>
        /// <para>Если возникают оба события, первым вызывается <see cref="PointerChanged"/>.</para>
        /// </remarks>
        event Action<long, long>? CapacityChanged;

        /// <summary>
        /// <para>Gets or sets the reserved capacity in bytes of this memory block.</para>
        /// <para>Возвращает или устанавливает зарезервированную ёмкость блока памяти в байтах.</para>
        /// </summary>
        /// <remarks>
        /// <para>When increasing the reservation, the implementation may reserve more than the requested capacity.</para>
        /// <para>При увеличении резервируемая ёмкость может превышать запрошенное значение.</para>
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <para>The assigned value is negative or less than <see cref="UsedCapacity"/>.</para>
        /// <para>Заданное значение меньше нуля или меньше <see cref="UsedCapacity"/>.</para>
        /// </exception>
        long ReservedCapacity
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set;
        }

        /// <summary>
        /// <para>Gets or sets the used capacity in bytes of this memory block.</para>
        /// <para>Возвращает или устанавливает используемый размер в блоке памяти (в байтах).</para>
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <para>The assigned value is negative or greater than <see cref="ReservedCapacity"/>.</para>
        /// <para>Заданное значение меньше нуля или больше <see cref="ReservedCapacity"/>.</para>
        /// </exception>
        long UsedCapacity
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set;
        }
    }
}
