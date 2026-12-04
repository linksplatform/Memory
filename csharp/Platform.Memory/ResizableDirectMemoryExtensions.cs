using System;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Provides helpers for resizable direct memory blocks.</para>
    /// <para>Предоставляет вспомогательные методы для блоков памяти с изменяемым размером и прямым доступом.</para>
    /// </summary>
    public static class ResizableDirectMemoryExtensions
    {
        /// <summary>Wraps a writable memory block for typed access and initialized growth.</summary>
        /// <typeparam name="T">The unmanaged element type.</typeparam>
        /// <param name="memory">The backing memory, which remains owned by the caller.</param>
        /// <returns>A typed view of the initialized elements.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="memory"/> is null.</exception>
        /// <exception cref="NotSupportedException"><paramref name="memory"/> is read-only.</exception>
        /// <exception cref="InvalidOperationException">The used byte count is not a multiple of the element size.</exception>
        public static IRawMemory<T> AsRawMemory<T>(this IResizableDirectMemory memory) where T : unmanaged =>
            new RawMemory<T>(memory);

        /// <summary>
        /// <para>Reserves room for at least the specified number of bytes beyond the used capacity, following the memory block's growth policy.</para>
        /// <para>Резервирует место как минимум для указанного числа байтов сверх используемой ёмкости согласно политике роста блока памяти.</para>
        /// </summary>
        /// <remarks>
        /// <para>The used capacity stays the same. A resize may invalidate existing pointers.</para>
        /// <para>Используемая ёмкость не меняется. При изменении размера существующие указатели могут стать недействительными.</para>
        /// </remarks>
        /// <param name="memory"><para>The memory block.</para><para>Блок памяти.</para></param>
        /// <param name="additional"><para>The number of additional bytes to make room for.</para><para>Количество дополнительных байтов, для которых нужно зарезервировать место.</para></param>
        /// <exception cref="ArgumentNullException"><para><paramref name="memory"/> is null.</para><para><paramref name="memory"/> равен null.</para></exception>
        /// <exception cref="ArgumentOutOfRangeException"><para><paramref name="additional"/> is negative.</para><para><paramref name="additional"/> меньше нуля.</para></exception>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        /// <exception cref="NotSupportedException">The memory is read-only and the request would increase its reservation.</exception>
        /// <exception cref="CapacityOverflowException"><para>The resulting reservation exceeds the supported maximum.</para><para>Итоговая ёмкость превышает поддерживаемый максимум.</para></exception>
        /// <exception cref="AllocationException"><para>The backing storage could not be allocated or resized.</para><para>Не удалось выделить хранилище или изменить его размер.</para></exception>
        public static void Reserve(this IResizableDirectMemory memory, long additional)
        {
            ArgumentNullException.ThrowIfNull(memory);
            ArgumentOutOfRangeException.ThrowIfNegative(additional);
            var usedCapacity = memory.UsedCapacity;
            if (additional > long.MaxValue - usedCapacity)
            {
                throw new CapacityOverflowException(nameof(additional), additional);
            }
            var requiredCapacity = usedCapacity + additional;
            if (requiredCapacity > memory.ReservedCapacity)
            {
                SetReservedCapacity(memory, requiredCapacity);
            }
        }

        /// <summary>
        /// <para>Attempts to increase the used capacity within the current reservation.</para>
        /// <para>Пытается увеличить используемую ёмкость в пределах текущей зарезервированной области.</para>
        /// </summary>
        /// <remarks>
        /// <para>Only the used byte count changes. The caller must initialize any new bytes before reading or exposing them.</para>
        /// <para>Изменяется только количество используемых байтов. Вызывающий код должен инициализировать новые байты перед чтением или передачей данных.</para>
        /// </remarks>
        /// <param name="memory"><para>The memory block.</para><para>Блок памяти.</para></param>
        /// <param name="additional"><para>The number of bytes to add to the used capacity.</para><para>Количество байтов, добавляемых к используемой ёмкости.</para></param>
        /// <returns><para><see langword="true"/> if the bytes fit, or <see langword="false"/> if there is insufficient space. For a read-only mapping, only a request for zero bytes fits.</para><para><see langword="true"/>, если байты помещаются, или <see langword="false"/>, если места недостаточно. В отображении только для чтения помещается только запрос на ноль байтов.</para></returns>
        /// <exception cref="ArgumentNullException"><para><paramref name="memory"/> is null.</para><para><paramref name="memory"/> равен null.</para></exception>
        /// <exception cref="ArgumentOutOfRangeException"><para><paramref name="additional"/> is negative.</para><para><paramref name="additional"/> меньше нуля.</para></exception>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        public static bool TryGrow(this IResizableDirectMemory memory, long additional)
        {
            ArgumentNullException.ThrowIfNull(memory);
            ArgumentOutOfRangeException.ThrowIfNegative(additional);
            var usedCapacity = memory.UsedCapacity;
            if (additional > memory.ReservedCapacity - usedCapacity)
            {
                return false;
            }
            SetUsedCapacityWithinReservation(memory, usedCapacity + additional);
            return true;
        }

        internal static void SetReservedCapacity(IResizableDirectMemory memory, long value)
        {
            if (memory is ResizableDirectMemoryBase builtIn)
            {
                builtIn.SetReservedCapacity(value);
            }
            else
            {
#pragma warning disable CS0618 // Support implementations of the original interface.
                memory.ReservedCapacity = value;
#pragma warning restore CS0618
            }
        }

        internal static void SetUsedCapacityWithinReservation(IResizableDirectMemory memory, long value)
        {
            if (memory is ResizableDirectMemoryBase builtIn)
            {
                builtIn.SetUsedCapacityWithinReservation(value);
            }
            else
            {
#pragma warning disable CS0618 // Support implementations of the original interface.
                memory.UsedCapacity = value;
#pragma warning restore CS0618
            }
        }
    }
}
