using System;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Provides helpers for resizable direct memory blocks.</para>
    /// <para>Предоставляет вспомогательные методы для блоков памяти с изменяемым размером и прямым доступом.</para>
    /// </summary>
    public static class ResizableDirectMemoryExtensions
    {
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
        /// <exception cref="OverflowException"><para>The required capacity exceeds <see cref="long.MaxValue"/>.</para><para>Требуемая ёмкость превышает <see cref="long.MaxValue"/>.</para></exception>
        public static void Reserve(this IResizableDirectMemory memory, long additional)
        {
            ArgumentNullException.ThrowIfNull(memory);
            ArgumentOutOfRangeException.ThrowIfNegative(additional);
            var usedCapacity = memory.UsedCapacity;
            if (additional > long.MaxValue - usedCapacity)
            {
                throw new OverflowException("Required capacity exceeds the maximum reserved capacity.");
            }
            var requiredCapacity = usedCapacity + additional;
            if (requiredCapacity > memory.ReservedCapacity)
            {
                memory.ReservedCapacity = requiredCapacity;
            }
        }
    }
}
