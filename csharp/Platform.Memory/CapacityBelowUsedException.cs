using System;

namespace Platform.Memory
{
    /// <summary>
    /// <para>The requested reservation cannot hold all the used bytes.</para>
    /// <para>Запрошенная ёмкость не вмещает все используемые байты.</para>
    /// </summary>
    public sealed class CapacityBelowUsedException : ArgumentOutOfRangeException
    {
        /// <summary>
        /// <para>Gets the requested reservation in bytes.</para>
        /// <para>Возвращает запрошенную ёмкость в байтах.</para>
        /// </summary>
        public long RequestedCapacity { get; }

        /// <summary>
        /// <para>Gets the used capacity in bytes.</para>
        /// <para>Возвращает используемую ёмкость в байтах.</para>
        /// </summary>
        public long UsedCapacity { get; }

        /// <summary>
        /// <para>Describes a reservation that would discard used bytes.</para>
        /// <para>Описывает запрос, при котором используемые байты были бы потеряны.</para>
        /// </summary>
        /// <param name="paramName"><para>The argument name.</para><para>Имя аргумента.</para></param>
        /// <param name="requestedCapacity"><para>The requested reservation in bytes.</para><para>Запрошенная ёмкость в байтах.</para></param>
        /// <param name="usedCapacity"><para>The used capacity in bytes.</para><para>Используемая ёмкость в байтах.</para></param>
        public CapacityBelowUsedException(string paramName, long requestedCapacity, long usedCapacity)
            : base(paramName, requestedCapacity, $"Cannot reserve {requestedCapacity} bytes while {usedCapacity} bytes are in use.")
        {
            RequestedCapacity = requestedCapacity;
            UsedCapacity = usedCapacity;
        }
    }
}
