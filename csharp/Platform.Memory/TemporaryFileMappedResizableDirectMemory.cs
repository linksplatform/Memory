using System.IO;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Represents a memory block stored as a temporary file on disk.</para>
    /// <para>Представляет блок памяти, хранящийся в виде временного файла на диске.</para>
    /// </summary>
    /// <remarks>
    /// <para>Disposing the memory block deletes the temporary file. <see cref="FileMappedResizableDirectMemory.FlushOnDispose"/> defaults to <see langword="false"/>.</para>
    /// <para>При высвобождении блока памяти временный файл удаляется. Значение <see cref="FileMappedResizableDirectMemory.FlushOnDispose"/> по умолчанию равно <see langword="false"/>.</para>
    /// </remarks>
    public class TemporaryFileMappedResizableDirectMemory : FileMappedResizableDirectMemory
    {
        #region DisposableBase Properties

        /// <inheritdoc/>
        protected override string ObjectName
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => $"Temporary file stored memory block at '{Path}' path.";
        }

        #endregion

        #region Constructors

        /// <inheritdoc cref="TemporaryFileMappedResizableDirectMemory(long, ILogger)"/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public TemporaryFileMappedResizableDirectMemory(long minimumReservedCapacity) : this(minimumReservedCapacity, null) { }

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="TemporaryFileMappedResizableDirectMemory"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="TemporaryFileMappedResizableDirectMemory"/>.</para>
        /// </summary>
        /// <param name="minimumReservedCapacity">
        /// <para>The requested minimum initial reservation in bytes, rounded up to whole pages with a minimum of one page.</para>
        /// <para>Запрошенная минимальная начальная ёмкость в байтах, округлённая вверх до целых страниц, минимум до одной страницы.</para>
        /// </param>
        /// <param name="logger"><para>The logger for mapped-file diagnostics. The default is <see cref="NullLogger.Instance"/>.</para><para>Журнал диагностики отображённого файла. По умолчанию используется <see cref="NullLogger.Instance"/>.</para></param>
        /// <exception cref="CapacityOverflowException"><para>The page-rounded initial reservation exceeds the supported maximum.</para><para>Округлённая до целых страниц начальная ёмкость превышает поддерживаемый максимум.</para></exception>
        /// <exception cref="AllocationException"><para>An I/O or memory allocation error occurred while creating or mapping the temporary file.</para><para>При создании или отображении временного файла произошла ошибка ввода-вывода или выделения памяти.</para></exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public TemporaryFileMappedResizableDirectMemory(long minimumReservedCapacity, ILogger? logger)
            : base(CreateTemporaryFile(), minimumReservedCapacity, logger)
        {
            FlushOnDispose = false;
        }

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="TemporaryFileMappedResizableDirectMemory"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="TemporaryFileMappedResizableDirectMemory"/>.</para>
        /// </summary>
        /// <exception cref="AllocationException"><para>An I/O or memory allocation error occurred while creating or mapping the temporary file.</para><para>При создании или отображении временного файла произошла ошибка ввода-вывода или выделения памяти.</para></exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public TemporaryFileMappedResizableDirectMemory() : this(MinimumCapacity) { }

        #endregion

        private static string CreateTemporaryFile()
        {
            try
            {
                return System.IO.Path.GetTempFileName();
            }
            catch (IOException error)
            {
                throw new AllocationException("Could not create a temporary file for the memory block.", error);
            }
        }

        #region DisposableBase Methods

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void Dispose(bool manual, bool wasDisposed)
        {
            try
            {
                base.Dispose(manual, wasDisposed);
            }
            finally
            {
                if (!wasDisposed)
                {
                    File.Delete(Path);
                }
            }
        }

        #endregion
    }
}
