using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32.SafeHandles;
using Platform.Disposables;
using Platform.Exceptions;
using Platform.Collections;
using Platform.IO;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Represents a memory block stored as a file on disk.</para>
    /// <para>Представляет блок памяти, хранящийся в виде файла на диске.</para>
    /// </summary>
    /// <remarks>
    /// <para>On open, <see cref="ResizableDirectMemoryBase.UsedCapacity"/> equals the original file length. On disposal, the file is truncated to the used capacity.</para>
    /// <para>При открытии значение <see cref="ResizableDirectMemoryBase.UsedCapacity"/> равно исходной длине файла. При высвобождении блока файл усекается до используемой ёмкости.</para>
    /// <para>If a <see cref="ResizableDirectMemoryBase.ReservedCapacity"/> change fails, the memory keeps its previous capacity and stays mapped. Read <see cref="ResizableDirectMemoryBase.Pointer"/> again after a successful resize, or after a failed truncation on Windows, where restoring the view can change its address. <see cref="ResizableDirectMemoryBase.PointerChanged"/> reports both cases.</para>
    /// <para>Если изменение <see cref="ResizableDirectMemoryBase.ReservedCapacity"/> не удалось, память сохраняет прежнюю ёмкость и остаётся отображённой. Повторно читайте <see cref="ResizableDirectMemoryBase.Pointer"/> после успешного изменения размера или после неудачного усечения в Windows, где восстановленное представление может получить другой адрес. <see cref="ResizableDirectMemoryBase.PointerChanged"/> сообщает об обоих случаях.</para>
    /// </remarks>
    public class FileMappedResizableDirectMemory : ResizableDirectMemoryBase
    {
        #region Fields
        private const int UserMappedFileHResult = unchecked((int)0x800704C8);
        private readonly FileMappedMemoryLog? _log;
        private readonly Lock _mappingLock = new();
        private SafeFileHandle? _fileHandle;
        private MemoryMappedViewAccessor? _accessor;
        private PeriodicTimer? _flushTimer;
        private bool _checkedForSparseFile;
        private bool _syncOnDispose;

        /// <summary>
        /// <para>The path to the memory-mapped file.</para>
        /// <para>Путь к файлу, отображённому в память.</para>
        /// </summary>
        [SuppressMessage("Design", "CA1051:Do not declare visible instance fields", Justification = "Derived classes can access this existing protected field.")]
        protected readonly string Path;

        #endregion

        /// <summary>
        /// <para>Gets whether explicit disposal flushes the view and syncs the file after truncation. Defaults to <see langword="true"/>.</para>
        /// <para>Указывает, сбрасывает ли явное высвобождение представление и синхронизирует ли файл после усечения. По умолчанию <see langword="true"/>.</para>
        /// </summary>
        public bool FlushOnDispose { get; init; } = true;

        #region DisposableBase Properties

        /// <inheritdoc/>
        protected override string ObjectName
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => $"File stored memory block at '{Path}' path.";
        }

        #endregion

        #region Constructors

        /// <inheritdoc cref="FileMappedResizableDirectMemory(string, long, ILogger)"/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FileMappedResizableDirectMemory(string path, long minimumReservedCapacity)
            : this(path, minimumReservedCapacity, null) { }

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="FileMappedResizableDirectMemory"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="FileMappedResizableDirectMemory"/>.</para>
        /// </summary>
        /// <param name="path"><para>The path of the file to open or create.</para><para>Путь к открываемому или создаваемому файлу.</para></param>
        /// <param name="minimumReservedCapacity">
        /// <para>The requested minimum initial reservation in bytes. The reservation is at least the existing file length and is rounded up to whole pages, with a minimum of one page.</para>
        /// <para>Запрошенная минимальная начальная ёмкость в байтах. Она не меньше существующей длины файла и округляется вверх до целых страниц, минимум до одной страницы.</para>
        /// </param>
        /// <param name="logger"><para>The logger for mapped-file diagnostics. The default is <see cref="NullLogger.Instance"/>.</para><para>Журнал диагностики отображённого файла. По умолчанию используется <see cref="NullLogger.Instance"/>.</para></param>
        /// <exception cref="CapacityOverflowException">
        /// <para>The page-rounded initial reservation exceeds the supported maximum for the mapping or backing file.</para>
        /// <para>Округлённая до целых страниц начальная ёмкость превышает предел отображения или файла.</para>
        /// </exception>
        /// <exception cref="AllocationException">
        /// <para>An I/O or memory allocation error occurred while opening or mapping the file.</para>
        /// <para>При открытии или отображении файла произошла ошибка ввода-вывода или выделения памяти.</para>
        /// </exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FileMappedResizableDirectMemory(string path, long minimumReservedCapacity, ILogger? logger)
        {
            Ensure.Always.ArgumentNotEmptyAndNotWhiteSpace(path, nameof(path));
            Path = path;
            _log = FileMappedMemoryLog.Create(logger ?? NullLogger.Instance);
            long size;
            try
            {
                size = FileHelpers.GetSize(path);
            }
            catch (IOException error)
            {
                throw new AllocationException("Could not read the mapped file length.", error);
            }
            var requiredCapacity = Math.Max(size, Math.Max(minimumReservedCapacity, MinimumCapacity));
            var remainder = requiredCapacity % MinimumCapacity;
            var padding = remainder == 0 ? 0 : MinimumCapacity - remainder;
            if (requiredCapacity > long.MaxValue - padding)
            {
                throw new CapacityOverflowException(nameof(minimumReservedCapacity), minimumReservedCapacity);
            }
            ReservedCapacity = requiredCapacity + padding;
            UsedCapacity = size;
        }

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="FileMappedResizableDirectMemory"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="FileMappedResizableDirectMemory"/>.</para>
        /// </summary>
        /// <param name="path"><para>The path of the file to open or create.</para><para>Путь к открываемому или создаваемому файлу.</para></param>
        /// <exception cref="CapacityOverflowException"><para>The page-rounded file length exceeds the supported maximum.</para><para>Округлённая до целых страниц длина файла превышает поддерживаемый максимум.</para></exception>
        /// <exception cref="AllocationException"><para>An I/O or memory allocation error occurred while opening or mapping the file.</para><para>При открытии или отображении файла произошла ошибка ввода-вывода или выделения памяти.</para></exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FileMappedResizableDirectMemory(string path) : this(path, MinimumCapacity) { }

        #endregion

        #region Durability

        /// <summary>
        /// <para>Flushes the entire mapped view, including the unused part of the reservation.</para>
        /// <para>Сбрасывает всё отображение, включая неиспользуемую часть зарезервированной ёмкости.</para>
        /// </summary>
        /// <remarks>
        /// <para>Use <see cref="Sync"/> for file data and metadata durability.</para>
        /// <para>Для надёжного сохранения данных и метаданных файла используйте <see cref="Sync"/>.</para>
        /// </remarks>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        public void Flush()
        {
            lock (_mappingLock)
            {
                Ensure.Always.NotDisposed(this);
                FlushView(_accessor);
            }
        }

        /// <summary>
        /// <para>Flushes the pages intersecting a byte range of the mapped view.</para>
        /// <para>Сбрасывает страницы, пересекающие диапазон байтов отображения.</para>
        /// </summary>
        /// <param name="offset"><para>The byte offset from the beginning of the mapping.</para><para>Смещение в байтах от начала отображения.</para></param>
        /// <param name="length"><para>The number of bytes to flush. An empty range is allowed at any valid offset, including the end.</para><para>Количество сбрасываемых байтов. Пустой диапазон допустим при любом допустимом смещении, включая конец отображения.</para></param>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        /// <exception cref="ArgumentOutOfRangeException"><para>The byte range is outside the reserved capacity.</para><para>Диапазон байтов выходит за пределы зарезервированной ёмкости.</para></exception>
        public void Flush(long offset, long length)
        {
            lock (_mappingLock)
            {
                Ensure.Always.NotDisposed(this);
                var capacity = _accessor?.Capacity ?? 0;
                ArgumentOutOfRangeException.ThrowIfNegative(offset);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, capacity);
                ArgumentOutOfRangeException.ThrowIfNegative(length);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(length, capacity - offset);
                if (length != 0)
                {
                    FlushRange(Pointer, offset, length);
                    _log?.Flushed(Path, offset, length);
                }
            }
        }

        /// <summary>
        /// <para>Flushes the mapped view and requests that the operating system persist file data and metadata to disk.</para>
        /// <para>Сбрасывает отображение и запрашивает у операционной системы запись данных и метаданных файла на диск.</para>
        /// </summary>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        public void Sync()
        {
            lock (_mappingLock)
            {
                Ensure.Always.NotDisposed(this);
                FlushView(_accessor);
                SyncFile(_fileHandle!);
            }
        }

        /// <summary>
        /// <para>Runs <see cref="Flush()"/> on the thread pool and completes when the view flush finishes.</para>
        /// <para>Выполняет <see cref="Flush()"/> в пуле потоков и завершается после сброса отображения.</para>
        /// </summary>
        /// <returns><para>A task representing the view flush.</para><para>Задача сброса отображения.</para></returns>
        public Task FlushAsync() => FlushAsync(CancellationToken.None);

        /// <summary>
        /// <para>Runs <see cref="Flush()"/> on the thread pool and completes when the view flush finishes.</para>
        /// <para>Выполняет <see cref="Flush()"/> в пуле потоков и завершается после сброса отображения.</para>
        /// </summary>
        /// <param name="cancellationToken"><para>Cancels a flush that has yet to start.</para><para>Отменяет сброс до начала его выполнения.</para></param>
        /// <returns><para>A task representing the view flush.</para><para>Задача сброса отображения.</para></returns>
        public Task FlushAsync(CancellationToken cancellationToken) =>
            Task.Run(Flush, cancellationToken);

        /// <summary>
        /// <para>Flushes the view on each timer tick until the memory is disposed.</para>
        /// <para>Сбрасывает отображение при каждом срабатывании таймера до высвобождения памяти.</para>
        /// </summary>
        /// <param name="interval"><para>The interval between timer ticks.</para><para>Интервал между срабатываниями таймера.</para></param>
        /// <returns><para>A task that completes when the periodic flush stops and reports any flush error.</para><para>Задача, которая завершается при остановке периодического сброса и сообщает об ошибках сброса.</para></returns>
        public Task FlushPeriodicallyAsync(TimeSpan interval) => FlushPeriodicallyAsync(interval, CancellationToken.None);

        /// <summary>
        /// <para>Flushes the view on each timer tick until canceled or the memory is disposed.</para>
        /// <para>Сбрасывает отображение при каждом срабатывании таймера до отмены или высвобождения памяти.</para>
        /// </summary>
        /// <param name="interval"><para>The interval between timer ticks.</para><para>Интервал между срабатываниями таймера.</para></param>
        /// <param name="cancellationToken"><para>Cancels the timer wait.</para><para>Отменяет ожидание таймера.</para></param>
        /// <returns><para>A task that completes when the periodic flush stops and reports any flush error.</para><para>Задача, которая завершается при остановке периодического сброса и сообщает об ошибках сброса.</para></returns>
        /// <exception cref="InvalidOperationException"><para>A periodic flush is already running.</para><para>Периодический сброс уже запущен.</para></exception>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        public async Task FlushPeriodicallyAsync(TimeSpan interval, CancellationToken cancellationToken)
        {
            PeriodicTimer timer;
            lock (_mappingLock)
            {
                Ensure.Always.NotDisposed(this);
                if (_flushTimer != null)
                {
                    throw new InvalidOperationException("A periodic flush is already running.");
                }
                _flushTimer = timer = new PeriodicTimer(interval);
            }

            try
            {
                while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
                {
                    lock (_mappingLock)
                    {
                        if (IsDisposed)
                        {
                            return;
                        }
                        FlushView(_accessor);
                    }
                }
            }
            finally
            {
                timer.Dispose();
                lock (_mappingLock)
                {
                    _flushTimer = null;
                }
            }
        }

        private void FlushView(MemoryMappedViewAccessor? accessor)
        {
            if (accessor != null)
            {
                accessor.Flush();
                _log?.Flushed(Path, 0, accessor.Capacity);
            }
        }

        private void SyncFile(SafeFileHandle fileHandle)
        {
            RandomAccess.FlushToDisk(fileHandle);
            _log?.Synced(Path);
        }

        private static unsafe void FlushRange(IntPtr viewAddress, long offset, long length)
        {
            // The mapping starts at file offset zero. msync requires a page-aligned address.
            var remainder = offset % MinimumCapacity;
            var address = (byte*)viewAddress + (offset - remainder);
            var byteCount = (nuint)(length + remainder);

            if (OperatingSystem.IsWindows())
            {
                if (FlushViewOfFile(address, byteCount))
                {
                    return;
                }
            }
            else
            {
                // MS_SYNC has different values in the Unix platform headers.
                const int linuxMsSync = 0x04;
                const int darwinMsSync = 0x10;
                const int freeBsdMsSync = 0;
                var flags = OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst()
                    || OperatingSystem.IsIOS() || OperatingSystem.IsTvOS()
                    ? darwinMsSync : OperatingSystem.IsFreeBSD() ? freeBsdMsSync : linuxMsSync;
                if (MSync(address, byteCount, flags) == 0)
                {
                    return;
                }
            }
            throw new IOException("Unable to flush the mapped byte range.", new Win32Exception(Marshal.GetLastPInvokeError()));
        }

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static unsafe extern bool FlushViewOfFile(byte* address, nuint length);

        [DllImport("libc", EntryPoint = "msync", ExactSpelling = true, SetLastError = true)]
        private static unsafe extern int MSync(byte* address, nuint length, int flags);

        #endregion

        #region Methods
        private unsafe MemoryMappedViewAccessor CreateView(
            SafeFileHandle fileHandle, long fileLength, long capacity, out IntPtr pointer)
        {
            using var mapping = MemoryMappedFile.CreateFromFile(fileHandle, null, Math.Max(fileLength, capacity),
                MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, leaveOpen: true);
            var accessor = mapping.CreateViewAccessor(0, capacity);
            try
            {
                byte* address = null;
                accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref address);
                pointer = new IntPtr(address);
                _log?.Mapped(Path, capacity);
                return accessor;
            }
            catch
            {
                Disposable.TryDisposeAndResetToDefault(ref accessor);
                throw;
            }
        }

        private void ReleaseView(MemoryMappedViewAccessor? accessor, bool flush = true)
        {
            if (accessor != null)
            {
                var capacity = _log is null ? 0 : accessor.Capacity;
                var view = accessor.SafeMemoryMappedViewHandle;
                view.ReleasePointer();
                if (flush)
                {
                    // Disposing a writable accessor flushes the view before closing it.
                    _log?.FlushingOnRelease(Path, capacity);
                }
                else
                {
                    // Closing the handle skips the accessor's implicit flush on disposal.
                    view.Dispose();
                }
                if (Disposable.TryDisposeAndResetToDefault(ref accessor))
                {
                    _log?.Unmapped(Path, capacity);
                }
                else
                {
                    _log?.ViewReleaseFailed(Path, capacity);
                }
            }
        }

        private void TruncateFile(SafeFileHandle fileHandle, long length)
        {
            RandomAccess.SetLength(fileHandle, length);
            _log?.Truncated(Path, length);
        }

        private void ReplaceView(MemoryMappedViewAccessor? accessor, IntPtr pointer)
        {
            var previous = _accessor;
            Pointer = pointer;
            _accessor = accessor;
            ReleaseView(previous);
        }

        private void ResizeKeepingView(SafeFileHandle fileHandle, long fileLength, long capacity)
        {
            var extended = false;
            if (capacity > fileLength)
            {
                if (OperatingSystem.IsWindows())
                {
                    if (!_checkedForSparseFile)
                    {
                        var sparseStatus = WindowsSparseFile.TryEnable(fileHandle);
                        _checkedForSparseFile = true;
                        _log?.SparseGrowth(Path, capacity, sparseStatus);
                    }
                }
                else
                {
                    _log?.SparseGrowth(Path, capacity, SparseFileStatus.FileSystemManaged);
                }

                try
                {
                    RandomAccess.SetLength(fileHandle, capacity);
                    extended = true;
                }
                catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == UserMappedFileHResult)
                {
                    // Creating the larger Windows mapping can extend the file while a view is live.
                    _log?.GrowingThroughMapping(Path, capacity);
                }
            }

            var pointer = IntPtr.Zero;
            MemoryMappedViewAccessor? accessor = null;
            try
            {
                if (capacity > 0)
                {
                    accessor = CreateView(fileHandle, fileLength, capacity, out pointer);
                }
                if (capacity < fileLength)
                {
                    TruncateFile(fileHandle, capacity);
                }
            }
            catch (Exception resizeError)
            {
                ReleaseView(accessor);
                if (extended)
                {
                    try
                    {
                        TruncateFile(fileHandle, fileLength);
                    }
                    catch (Exception restoreError)
                    {
                        throw new AggregateException("The view could not be resized and the original file length could not be restored.",
                            resizeError, restoreError);
                    }
                }
                throw;
            }
            ReplaceView(accessor, pointer);
        }

        private void TruncateOnWindows(SafeFileHandle fileHandle, long fileLength, long oldCapacity, long newCapacity)
        {
            // Windows requires all views of the file to be closed before truncation.
            ReplaceView(null, IntPtr.Zero);
            try
            {
                TruncateFile(fileHandle, newCapacity);
                if (newCapacity > 0)
                {
                    ReplaceView(CreateView(fileHandle, newCapacity, newCapacity, out var pointer), pointer);
                }
            }
            catch (Exception resizeError)
            {
                try
                {
                    if (RandomAccess.GetLength(fileHandle) != fileLength)
                    {
                        // The base class prevents truncating any bytes in UsedCapacity.
                        RandomAccess.SetLength(fileHandle, fileLength);
                    }
                    if (oldCapacity > 0)
                    {
                        ReplaceView(CreateView(fileHandle, fileLength, oldCapacity, out var pointer), pointer);
                    }
                }
                catch (Exception restoreError)
                {
                    _fileHandle = null;
                    fileHandle.Dispose();
                    Destruct();
                    throw new AggregateException("The view could not be resized or restored.", resizeError, restoreError);
                }
                throw;
            }
        }

        #endregion

        #region ResizableDirectMemoryBase Methods

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
        {
            try
            {
                if (IntPtr.Size == 4 && newReservedCapacity > uint.MaxValue)
                {
                    throw new CapacityOverflowException(nameof(newReservedCapacity), newReservedCapacity);
                }

                lock (_mappingLock)
                {
                    Ensure.Always.NotDisposed(this);
                    var fileHandle = _fileHandle ?? File.OpenHandle(Path, FileMode.OpenOrCreate, FileAccess.ReadWrite);
                    try
                    {
                        var fileLength = RandomAccess.GetLength(fileHandle);
                        if (OperatingSystem.IsWindows() && newReservedCapacity < fileLength)
                        {
                            TruncateOnWindows(fileHandle, fileLength, oldReservedCapacity, newReservedCapacity);
                        }
                        else
                        {
                            ResizeKeepingView(fileHandle, fileLength, newReservedCapacity);
                        }
                        _fileHandle = fileHandle;
                    }
                    catch (ArgumentOutOfRangeException error)
                    {
                        // The runtime can report native file-size limits as a range error for a valid byte count.
                        throw new CapacityOverflowException(newReservedCapacity, error);
                    }
                    finally
                    {
                        if (_fileHandle == null)
                        {
                            _checkedForSparseFile = false;
                            fileHandle.Dispose();
                        }
                    }
                }
            }
            catch (Exception error) when (_log != null)
            {
                var cause = error is CapacityOverflowException { InnerException: { } innerError } ? innerError : error;
                _log.ResizeFailed(Path, oldReservedCapacity, newReservedCapacity, cause);
                throw;
            }
            _log?.Resized(Path, oldReservedCapacity, newReservedCapacity);
        }

        /// <inheritdoc/>
        protected override void Dispose(bool manual)
        {
            lock (_mappingLock)
            {
                base.Dispose(manual);
            }
        }

        /// <inheritdoc/>
        protected override void Dispose(bool manual, bool wasDisposed)
        {
            _flushTimer?.Dispose();
            _syncOnDispose = manual && FlushOnDispose;
            base.Dispose(manual, wasDisposed);
            if (_fileHandle != null)
            {
                // A zero-size reservation still has a file handle, but no pointer to dispose.
                DisposeBackingFile(0);
            }
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void DisposePointer(IntPtr pointer, long usedCapacity) => DisposeBackingFile(usedCapacity);

        private void DisposeBackingFile(long usedCapacity)
        {
            using var fileHandle = _fileHandle!;
            var accessor = _accessor;
            _fileHandle = null;
            _accessor = null;
            try
            {
                if (_syncOnDispose)
                {
                    FlushView(accessor);
                }
            }
            finally
            {
                ReleaseView(accessor, flush: false);
                if (accessor != null)
                {
                    TruncateFile(fileHandle, usedCapacity);
                }
                if (_syncOnDispose)
                {
                    SyncFile(fileHandle);
                }
            }
        }

        #endregion
    }
}
