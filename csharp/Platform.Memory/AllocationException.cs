using System;
using System.IO;

namespace Platform.Memory
{
    /// <summary>
    /// <para>The allocator or the operating system could not obtain the requested storage.</para>
    /// <para>Аллокатор или операционная система не смогли выделить запрошенное хранилище.</para>
    /// </summary>
    /// <remarks>
    /// <para><see cref="Exception.InnerException"/> contains the original <see cref="OutOfMemoryException"/> or <see cref="IOException"/>.</para>
    /// <para><see cref="Exception.InnerException"/> содержит исходное исключение <see cref="OutOfMemoryException"/> или <see cref="IOException"/>.</para>
    /// </remarks>
    public sealed class AllocationException : IOException
    {
        /// <summary>
        /// <para>Describes a storage failure and preserves its original cause.</para>
        /// <para>Описывает сбой хранилища и сохраняет его исходную причину.</para>
        /// </summary>
        /// <param name="message"><para>The error message.</para><para>Сообщение об ошибке.</para></param>
        /// <param name="innerException"><para>The original failure.</para><para>Исходное исключение.</para></param>
        public AllocationException(string message, Exception innerException) : base(message, innerException)
        {
            if (innerException is IOException)
            {
                HResult = innerException.HResult;
            }
        }
    }
}
