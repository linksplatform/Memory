using System;

namespace Platform.Memory
{
    /// <summary>
    /// <para>There is too little space in the current reservation to grow the used capacity.</para>
    /// <para>В текущей зарезервированной области недостаточно места для увеличения используемой ёмкости.</para>
    /// </summary>
    public sealed class OverGrowException : ArgumentOutOfRangeException
    {
        /// <summary>
        /// <para>Gets the requested increase in used capacity, in bytes.</para>
        /// <para>Возвращает запрошенное увеличение используемой ёмкости в байтах.</para>
        /// </summary>
        public long ToGrow { get; }

        /// <summary>
        /// <para>Gets the available space in the reservation, in bytes.</para>
        /// <para>Возвращает доступное место в зарезервированной области в байтах.</para>
        /// </summary>
        public long Available { get; }

        /// <summary>
        /// <para>Describes an increase that cannot fit in the reservation.</para>
        /// <para>Описывает увеличение, которое не помещается в зарезервированной области.</para>
        /// </summary>
        /// <param name="toGrow"><para>The requested increase in bytes.</para><para>Запрошенное увеличение в байтах.</para></param>
        /// <param name="available"><para>The available space in bytes.</para><para>Доступное место в байтах.</para></param>
        public OverGrowException(long toGrow, long available) : this(toGrow, available, nameof(toGrow), toGrow) { }

        internal OverGrowException(long toGrow, long available, string paramName, long requestedValue)
            : base(paramName, requestedValue, $"Cannot grow by {toGrow} bytes with only {available} bytes available.")
        {
            ToGrow = toGrow;
            Available = available;
        }
    }
}
