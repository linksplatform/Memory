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
        /// <para>Occurs when a change to <see cref="ReservedCapacity"/> changes the pointer. The arguments are the old and new addresses.</para>
        /// <para>Возникает, когда изменение <see cref="ReservedCapacity"/> меняет указатель. Аргументы содержат старый и новый адреса.</para>
        /// </summary>
        /// <remarks>
        /// <para>After a successful change, the new reservation is already in effect when the event runs. If the change fails but the block still moves, the event runs with the old reservation before the exception propagates. Treat the old address only as a value for comparison.</para>
        /// <para>После успешного изменения к моменту события новая ёмкость уже установлена. Если изменение не удалось, но блок всё же переместился, событие вызывается с прежней ёмкостью до распространения исключения. Старый адрес можно использовать только для сравнения.</para>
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
        /// <exception cref="NotSupportedException">The memory is read-only and the assignment would change its capacity.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <para>The assigned value is negative.</para>
        /// <para>Заданное значение меньше нуля.</para>
        /// </exception>
        /// <exception cref="CapacityBelowUsedException">
        /// <para>The assigned value is nonnegative and less than <see cref="UsedCapacity"/>.</para>
        /// <para>Заданное значение неотрицательное и меньше <see cref="UsedCapacity"/>.</para>
        /// </exception>
        /// <exception cref="CapacityOverflowException">
        /// <para>The resulting reservation exceeds the supported maximum, including any rounding required by the growth policy.</para>
        /// <para>Итоговая ёмкость превышает поддерживаемый максимум с учётом округления согласно политике роста.</para>
        /// </exception>
        /// <exception cref="AllocationException">
        /// <para>The backing storage could not be allocated or resized.</para>
        /// <para>Не удалось выделить хранилище или изменить его размер.</para>
        /// </exception>
        /// <exception cref="AggregateException">
        /// <para>The resize failed and restoring the storage or reporting its new pointer also failed.</para>
        /// <para>Не удалось изменить размер, а также восстановить хранилище или сообщить о новом адресе.</para>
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
        /// <remarks>
        /// <para>Initialize newly used bytes before reading or exposing them. Use <see cref="ResizableDirectMemoryExtensions.AsRawMemory{T}(IResizableDirectMemory)"/> for typed growth that initializes each new element.</para>
        /// <para>Инициализируйте новые используемые байты перед их чтением или передачей. Для типизированного увеличения с инициализацией каждого нового элемента используйте <see cref="ResizableDirectMemoryExtensions.AsRawMemory{T}(IResizableDirectMemory)"/>.</para>
        /// </remarks>
        /// <exception cref="NotSupportedException">The memory is read-only and the assignment would change its capacity.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <para>The assigned value is negative.</para>
        /// <para>Заданное значение меньше нуля.</para>
        /// </exception>
        /// <exception cref="OverGrowException">
        /// <para>The assigned value exceeds <see cref="ReservedCapacity"/>.</para>
        /// <para>Заданное значение превышает <see cref="ReservedCapacity"/>.</para>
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
