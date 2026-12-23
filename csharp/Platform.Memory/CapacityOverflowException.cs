using System;

namespace Platform.Memory
{
    /// <summary>
    /// <para>The resulting capacity exceeds the supported maximum.</para>
    /// <para>Итоговая ёмкость превышает поддерживаемый максимум.</para>
    /// </summary>
    public sealed class CapacityOverflowException : ArgumentOutOfRangeException
    {
        /// <summary>
        /// <para>Describes a request whose resulting capacity is too large.</para>
        /// <para>Описывает запрос, итоговая ёмкость которого слишком велика.</para>
        /// </summary>
        /// <param name="paramName"><para>The argument name.</para><para>Имя аргумента.</para></param>
        /// <param name="requestedValue"><para>The supplied argument value.</para><para>Переданное значение аргумента.</para></param>
        public CapacityOverflowException(string paramName, long requestedValue)
            : base(paramName, requestedValue, "The resulting capacity exceeds the supported maximum.") { }

        internal CapacityOverflowException(long capacity, ArgumentOutOfRangeException innerException)
            : base($"The resulting capacity of {capacity} bytes exceeds the supported maximum.", innerException) { }
    }
}
