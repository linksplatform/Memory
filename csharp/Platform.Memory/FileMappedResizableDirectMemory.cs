using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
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
    /// <para>On open, <see cref="ResizableDirectMemoryBase.UsedCapacity"/> equals the original file length.
    /// Writable mappings truncate the file to the used capacity on disposal. Read-only mappings
    /// use the exact file length as their fixed capacity and leave the file unchanged.</para>
    /// <para>При открытии значение <see cref="ResizableDirectMemoryBase.UsedCapacity"/> равно исходной длине файла.
    /// При высвобождении доступного для записи блока файл усекается до используемой ёмкости.
    /// Блок только для чтения имеет фиксированную ёмкость, равную длине файла, и не изменяет файл.</para>
    /// <para>If a <see cref="ResizableDirectMemoryBase.ReservedCapacity"/> change fails, the memory keeps its previous capacity and stays mapped. Read <see cref="ResizableDirectMemoryBase.Pointer"/> again after a successful resize, or after a failed resize on Windows, where restoring the view can change its address. <see cref="ResizableDirectMemoryBase.PointerChanged"/> reports both cases.</para>
    /// <para>Если изменение <see cref="ResizableDirectMemoryBase.ReservedCapacity"/> не удалось, память сохраняет прежнюю ёмкость и остаётся отображённой. Повторно читайте <see cref="ResizableDirectMemoryBase.Pointer"/> после успешного или неудачного изменения размера в Windows, где восстановленное представление может получить другой адрес. <see cref="ResizableDirectMemoryBase.PointerChanged"/> сообщает об обоих случаях.</para>
    /// </remarks>
    public class FileMappedResizableDirectMemory : ResizableDirectMemoryBase
    {
        #region Fields
        private const int UserMappedFileHResult = unchecked((int)0x800704C8);
        private static readonly IMapper DefaultMapper = new MemoryMappedFileMapper();
        private readonly IMapper _mapper;
        private readonly FileMappedMemoryLog? _log;
        private readonly Lock _mappingLock = new();
        private SafeFileHandle? _fileHandle;
        private SafeBuffer? _view;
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
        /// <para>Gets whether explicit disposal of a writable mapping flushes the view and syncs the file after truncation. Defaults to <see langword="true"/>.</para>
        /// <para>Указывает, сбрасывает ли явное высвобождение доступное для записи представление и синхронизирует ли файл после усечения. По умолчанию <see langword="true"/>.</para>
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
            : this(path, DefaultMapper, minimumReservedCapacity, logger) { }

        /// <inheritdoc cref="FileMappedResizableDirectMemory(string, long)"/>
        public FileMappedResizableDirectMemory(string path, int minimumReservedCapacity)
            : this(path, (long)minimumReservedCapacity) { }

        /// <inheritdoc cref="FileMappedResizableDirectMemory(string, IMapper, long, ILogger)"/>
        public FileMappedResizableDirectMemory(string path, IMapper mapper, long minimumReservedCapacity)
            : this(path, mapper, minimumReservedCapacity, null) { }

        /// <summary>Opens or creates a writable file mapping using the supplied backend.</summary>
        /// <param name="path">The path of the file to open or create.</param>
        /// <param name="mapper">The backend that creates and releases views.</param>
        /// <param name="minimumReservedCapacity">The requested minimum initial reservation in bytes, rounded up to whole pages with a minimum of one page.</param>
        /// <param name="logger">The optional logger for mapped-file diagnostics.</param>
        /// <exception cref="CapacityOverflowException">The page-rounded initial reservation exceeds the supported maximum.</exception>
        /// <exception cref="AllocationException">An I/O or memory allocation error occurred while opening or mapping the file.</exception>
        public FileMappedResizableDirectMemory(string path, IMapper mapper, long minimumReservedCapacity, ILogger? logger)
            : this(path, minimumReservedCapacity, FileAccess.ReadWrite, mapper, logger) { }

        /// <summary>Opens a file mapping with the requested access using the .NET backend.</summary>
        /// <param name="path">The file path. Read-only mode requires an existing file.</param>
        /// <param name="access">Either <see cref="FileAccess.Read"/> or <see cref="FileAccess.ReadWrite"/>.</param>
        /// <exception cref="FileNotFoundException">The file does not exist and read-only access was requested.</exception>
        /// <exception cref="CapacityOverflowException">The initial view length exceeds the supported maximum.</exception>
        /// <exception cref="AllocationException">The view could not be allocated or the writable backing file could not be opened.</exception>
        public FileMappedResizableDirectMemory(string path, FileAccess access) : this(path, DefaultMapper, access) { }

        /// <inheritdoc cref="FileMappedResizableDirectMemory(string, IMapper, FileAccess, ILogger)"/>
        public FileMappedResizableDirectMemory(string path, IMapper mapper, FileAccess access)
            : this(path, mapper, access, null) { }

        /// <summary>Opens a file mapping with the requested access using the supplied backend.</summary>
        /// <param name="path">The file path. Read-only mode requires an existing file.</param>
        /// <param name="mapper">The backend that creates and releases views.</param>
        /// <param name="access">Either <see cref="FileAccess.Read"/> or <see cref="FileAccess.ReadWrite"/>.</param>
        /// <param name="logger">The optional logger for mapped-file diagnostics.</param>
        /// <exception cref="FileNotFoundException">The file does not exist and read-only access was requested.</exception>
        /// <exception cref="CapacityOverflowException">The initial view length exceeds the supported maximum.</exception>
        /// <exception cref="AllocationException">The view could not be allocated or the writable backing file could not be opened.</exception>
        public FileMappedResizableDirectMemory(string path, IMapper mapper, FileAccess access, ILogger? logger)
            : this(path, MinimumCapacity, access, mapper, logger) { }

        private FileMappedResizableDirectMemory(string path, long minimumReservedCapacity, FileAccess access, IMapper mapper, ILogger? logger)
        {
            Ensure.Always.ArgumentNotEmptyAndNotWhiteSpace(path, nameof(path));
            ArgumentNullException.ThrowIfNull(mapper);
            FileMapping.ValidateAccess(access);
            Path = path;
            _mapper = mapper;
            _log = FileMappedMemoryLog.Create(logger ?? NullLogger.Instance);
            if (access == FileAccess.Read)
            {
                OpenReadOnly();
                return;
            }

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
                FlushView(_view);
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
                var capacity = (long)(_view?.ByteLength ?? 0);
                ArgumentOutOfRangeException.ThrowIfNegative(offset);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, capacity);
                ArgumentOutOfRangeException.ThrowIfNegative(length);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(length, capacity - offset);
                if (length != 0 && !IsReadOnly && _view is not null)
                {
                    _mapper.Flush(_view, offset, length);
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
                FlushView(_view);
                if (!IsReadOnly && _fileHandle is not null)
                {
                    SyncFile(_fileHandle);
                }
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
                        FlushView(_view);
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

        private void FlushView(SafeBuffer? view)
        {
            if (!IsReadOnly && view is not null)
            {
                _mapper.Flush(view);
                _log?.Flushed(Path, 0, (long)view.ByteLength);
            }
        }

        private void SyncFile(SafeFileHandle fileHandle)
        {
            RandomAccess.FlushToDisk(fileHandle);
            _log?.Synced(Path);
        }

        #endregion

        #region Methods

        /// <summary>Views the complete unmanaged elements in the used bytes.</summary>
        /// <typeparam name="T">The type of element to read in native byte order.</typeparam>
        /// <returns>A read-only span over the complete elements. Any partial trailing element is omitted.</returns>
        /// <remarks>Keep this mapping alive and open, and stop using the span before resizing or disposing the mapping.</remarks>
        /// <exception cref="OverflowException">The element count exceeds the length of a span. Use the overload that takes a byte offset and count.</exception>
        public unsafe ReadOnlySpan<T> AsReadOnlySpan<T>() where T : unmanaged =>
            new((void*)Pointer, checked((int)(UsedCapacity / sizeof(T))));

        /// <summary>Views a range of complete unmanaged elements within the used bytes.</summary>
        /// <typeparam name="T">The type of element to read in native byte order.</typeparam>
        /// <param name="byteOffset">The byte offset from the beginning of the file mapping.</param>
        /// <param name="length">The number of elements in the view.</param>
        /// <returns>A read-only span over the requested elements.</returns>
        /// <remarks>Keep this mapping alive and open, and stop using the span before resizing or disposing the mapping.</remarks>
        /// <exception cref="ArgumentOutOfRangeException">The offset or length is negative, or the requested range exceeds the used bytes.</exception>
        public unsafe ReadOnlySpan<T> AsReadOnlySpan<T>(long byteOffset, int length) where T : unmanaged
        {
            ArgumentOutOfRangeException.ThrowIfNegative(byteOffset);
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            var size = Size;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(byteOffset, size);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((long)length, (size - byteOffset) / sizeof(T), nameof(length));
            return new ReadOnlySpan<T>((byte*)Pointer + byteOffset, length);
        }

        private void OpenReadOnly()
        {
            var fileHandle = File.OpenHandle(Path, share: FileShare.ReadWrite);
            try
            {
                var capacity = RandomAccess.GetLength(fileHandle);
                if (capacity > 0)
                {
                    FileMapping.ValidateCapacity(capacity);
                    ReplaceView(CreateView(fileHandle, capacity, FileAccess.Read));
                }
                InitializeReadOnlyCapacity(capacity);
                _fileHandle = fileHandle;
            }
            catch (Exception error) when (error is (OutOfMemoryException or IOException) and not AllocationException)
            {
                throw new AllocationException("Could not map the file for reading.", error);
            }
            finally
            {
                if (_fileHandle is null)
                {
                    fileHandle.Dispose();
                }
            }
        }

        private SafeBuffer CreateView(SafeFileHandle fileHandle, long capacity, FileAccess access)
        {
            var view = _mapper.Map(fileHandle, capacity, access);
            _log?.Mapped(Path, capacity);
            return view;
        }

        private void ReleaseView(SafeBuffer? view, bool flush)
        {
            if (view is null)
            {
                return;
            }

            var capacity = _log is null ? 0 : (long)view.ByteLength;
            if (flush)
            {
                // Preserve the best-effort flush that the managed view performed on resize.
                _log?.FlushingOnRelease(Path, capacity);
                try
                {
                    _mapper.Flush(view);
                }
                catch (Exception)
                {
                    _log?.ViewReleaseFailed(Path, capacity);
                }
            }

            _mapper.Unmap(view);
            _log?.Unmapped(Path, capacity);
        }

        private void TruncateFile(SafeFileHandle fileHandle, long length)
        {
            RandomAccess.SetLength(fileHandle, length);
            _log?.Truncated(Path, length);
        }

        private void ReplaceView(SafeBuffer? view)
        {
            var previous = _view;
            Pointer = view is null ? IntPtr.Zero : GetViewAddress(view);
            _view = view;
            ReleaseView(previous, flush: true);
        }

        private static unsafe IntPtr GetViewAddress(SafeBuffer view)
        {
            byte* address = null;
            view.AcquirePointer(ref address);
            view.ReleasePointer();
            return (IntPtr)address;
        }

        private void ResizeKeepingView(SafeFileHandle fileHandle, long fileLength, long oldCapacity, long capacity)
        {
            if (capacity > fileLength)
            {
                if (!OperatingSystem.IsWindows())
                {
                    _log?.SparseGrowth(Path, capacity, SparseFileStatus.FileSystemManaged);
                }
                else if (!_checkedForSparseFile)
                {
                    var sparseStatus = WindowsSparseFile.TryEnable(fileHandle);
                    _checkedForSparseFile = true;
                    _log?.SparseGrowth(Path, capacity, sparseStatus);
                }

                try
                {
                    RandomAccess.SetLength(fileHandle, capacity);
                }
                catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == UserMappedFileHResult)
                {
                    // Creating the larger Windows mapping can extend the file while a view is live.
                    _log?.GrowingThroughMapping(Path, capacity);
                }
            }

            SafeBuffer? view = null;
            try
            {
                if (capacity > oldCapacity && _view is not null && _mapper is NativeMapper && NativeMapper.TryGrow(_view, capacity))
                {
                    Pointer = GetViewAddress(_view);
                    return;
                }
                if (capacity > 0)
                {
                    view = CreateView(fileHandle, capacity, FileAccess.ReadWrite);
                }
                if (capacity < fileLength)
                {
                    TruncateFile(fileHandle, capacity);
                }
            }
            catch (Exception resizeError)
            {
                ReleaseView(view, flush: false);
                if (capacity > fileLength)
                {
                    try
                    {
                        var currentLength = RandomAccess.GetLength(fileHandle);
                        if (currentLength != fileLength)
                        {
                            if (OperatingSystem.IsWindows() && _view is not null)
                            {
                                // Creating a Windows mapping can extend the file before mapping its view fails.
                                TruncateOnWindows(fileHandle, currentLength, oldCapacity, fileLength, oldCapacity);
                            }
                            else
                            {
                                TruncateFile(fileHandle, fileLength);
                            }
                        }
                    }
                    catch (Exception restoreError)
                    {
                        throw new AggregateException("The view could not be resized and the original file length could not be restored.",
                            resizeError, restoreError);
                    }
                }
                throw;
            }
            ReplaceView(view);
        }

        private void TruncateOnWindows(SafeFileHandle fileHandle, long fileLength, long oldCapacity, long newLength, long newCapacity)
        {
            // Windows requires all views of the file to be closed before truncation.
            ReplaceView(null);
            try
            {
                TruncateFile(fileHandle, newLength);
                if (newCapacity > 0)
                {
                    ReplaceView(CreateView(fileHandle, newCapacity, FileAccess.ReadWrite));
                }
            }
            catch (Exception resizeError)
            {
                try
                {
                    if (RandomAccess.GetLength(fileHandle) != fileLength)
                    {
                        // The base class prevents truncating any bytes in UsedCapacity.
                        TruncateFile(fileHandle, fileLength);
                    }
                    if (oldCapacity > 0)
                    {
                        ReplaceView(CreateView(fileHandle, oldCapacity, FileAccess.ReadWrite));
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
                Resize(oldReservedCapacity, newReservedCapacity);
            }
            catch (Exception error) when (_log != null)
            {
                var cause = error is CapacityOverflowException { InnerException: { } innerError } ? innerError : error;
                _log.ResizeFailed(Path, oldReservedCapacity, newReservedCapacity, cause);
                throw;
            }
            _log?.Resized(Path, oldReservedCapacity, newReservedCapacity);
        }

        private void Resize(long oldReservedCapacity, long newReservedCapacity)
        {
            if (newReservedCapacity > 0)
            {
                FileMapping.ValidateCapacity(newReservedCapacity);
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
                        TruncateOnWindows(fileHandle, fileLength, oldReservedCapacity, newReservedCapacity, newReservedCapacity);
                    }
                    else
                    {
                        ResizeKeepingView(fileHandle, fileLength, oldReservedCapacity, newReservedCapacity);
                    }
                    _fileHandle = fileHandle;
                }
                catch (ArgumentOutOfRangeException error) when (error is not CapacityOverflowException)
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
            _syncOnDispose = manual && FlushOnDispose && !IsReadOnly;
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
            var view = _view;
            _fileHandle = null;
            _view = null;
            try
            {
                if (_syncOnDispose)
                {
                    FlushView(view);
                }
            }
            finally
            {
                ReleaseView(view, flush: false);
                if (view is not null && !IsReadOnly)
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
