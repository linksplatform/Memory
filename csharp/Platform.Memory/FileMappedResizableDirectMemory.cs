using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
    public unsafe class FileMappedResizableDirectMemory : ResizableDirectMemoryBase
    {
        #region Fields
        private const int UserMappedFileHResult = unchecked((int)0x800704C8);
        private static readonly IMapper DefaultMapper = new MemoryMappedFileMapper();
        private readonly IMapper _mapper;
        private SafeFileHandle? _fileHandle;
        private SafeBuffer? _view;
        private bool _checkedForSparseFile;

        /// <summary>
        /// <para>The path to the memory-mapped file.</para>
        /// <para>Путь к файлу, отображённому в память.</para>
        /// </summary>
        [SuppressMessage("Design", "CA1051:Do not declare visible instance fields", Justification = "Derived classes can access this existing protected field.")]
        protected readonly string Path;

        #endregion

        #region DisposableBase Properties

        /// <inheritdoc/>
        protected override string ObjectName
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => $"File stored memory block at '{Path}' path.";
        }

        #endregion

        #region Constructors

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="FileMappedResizableDirectMemory"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="FileMappedResizableDirectMemory"/>.</para>
        /// </summary>
        /// <param name="path"><para>The path of the file to open or create.</para><para>Путь к открываемому или создаваемому файлу.</para></param>
        /// <param name="minimumReservedCapacity">
        /// <para>The requested minimum initial reservation in bytes. The reservation is at least the existing file length and is rounded up to whole pages, with a minimum of one page.</para>
        /// <para>Запрошенная минимальная начальная ёмкость в байтах. Она не меньше существующей длины файла и округляется вверх до целых страниц, минимум до одной страницы.</para>
        /// </param>
        /// <exception cref="OverflowException">
        /// <para>Rounding the initial reservation to a whole page would exceed <see cref="long.MaxValue"/>.</para>
        /// <para>При округлении начальной ёмкости до целой страницы результат превысил бы <see cref="long.MaxValue"/>.</para>
        /// </exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FileMappedResizableDirectMemory(string path, long minimumReservedCapacity)
            : this(path, minimumReservedCapacity, DefaultMapper) { }

        /// <inheritdoc cref="FileMappedResizableDirectMemory(string, long)"/>
        public FileMappedResizableDirectMemory(string path, int minimumReservedCapacity)
            : this(path, (long)minimumReservedCapacity) { }

        /// <summary>Opens or creates a writable file mapping using the supplied backend.</summary>
        /// <param name="path">The path of the file to open or create.</param>
        /// <param name="minimumReservedCapacity">The requested minimum initial reservation in bytes, rounded up to whole pages with a minimum of one page.</param>
        /// <param name="mapper">The backend that creates and releases views.</param>
        public FileMappedResizableDirectMemory(string path, long minimumReservedCapacity, IMapper mapper)
            : this(path, minimumReservedCapacity, FileAccess.ReadWrite, mapper) { }

        /// <inheritdoc cref="FileMappedResizableDirectMemory(string, long, IMapper)"/>
        public FileMappedResizableDirectMemory(string path, int minimumReservedCapacity, IMapper mapper)
            : this(path, (long)minimumReservedCapacity, mapper) { }

        /// <summary>Opens a file mapping with the requested access using the .NET backend.</summary>
        /// <param name="path">The file path. Read-only mode requires an existing file.</param>
        /// <param name="access">Either <see cref="FileAccess.Read"/> or <see cref="FileAccess.ReadWrite"/>.</param>
        public FileMappedResizableDirectMemory(string path, FileAccess access) : this(path, access, DefaultMapper) { }

        /// <summary>Opens a file mapping with the requested access using the supplied backend.</summary>
        /// <param name="path">The file path. Read-only mode requires an existing file.</param>
        /// <param name="access">Either <see cref="FileAccess.Read"/> or <see cref="FileAccess.ReadWrite"/>.</param>
        /// <param name="mapper">The backend that creates and releases views.</param>
        public FileMappedResizableDirectMemory(string path, FileAccess access, IMapper mapper)
            : this(path, MinimumCapacity, access, mapper) { }

        private FileMappedResizableDirectMemory(string path, long minimumReservedCapacity, FileAccess access, IMapper mapper)
        {
            Ensure.Always.ArgumentNotEmptyAndNotWhiteSpace(path, nameof(path));
            ArgumentNullException.ThrowIfNull(mapper);
            FileMapping.ValidateAccess(access);
            Path = path;
            _mapper = mapper;
            if (access == FileAccess.Read)
            {
                OpenReadOnly();
                return;
            }

            var size = FileHelpers.GetSize(path);
            var requiredCapacity = Math.Max(size, Math.Max(minimumReservedCapacity, MinimumCapacity));
            var remainder = requiredCapacity % MinimumCapacity;
            var padding = remainder == 0 ? 0 : MinimumCapacity - remainder;
            if (requiredCapacity > long.MaxValue - padding)
            {
                throw new OverflowException("Mapped file exceeds the maximum reserved capacity.");
            }
            ReservedCapacity = requiredCapacity + padding;
            UsedCapacity = size;
        }

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="FileMappedResizableDirectMemory"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="FileMappedResizableDirectMemory"/>.</para>
        /// </summary>
        /// <param name="path"><para>The path of the file to open or create.</para><para>Путь к открываемому или создаваемому файлу.</para></param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FileMappedResizableDirectMemory(string path) : this(path, MinimumCapacity) { }

        #endregion

        #region Methods

        /// <summary>Views the complete unmanaged elements in the used bytes.</summary>
        /// <typeparam name="T">The type of element to read in native byte order.</typeparam>
        /// <returns>A read-only span over the complete elements. Any partial trailing element is omitted.</returns>
        /// <remarks>Keep this mapping alive and open, and stop using the span before resizing or disposing the mapping.</remarks>
        /// <exception cref="OverflowException">The element count exceeds the length of a span. Use the overload that takes a byte offset and count.</exception>
        public ReadOnlySpan<T> AsReadOnlySpan<T>() where T : unmanaged =>
            new((void*)Pointer, checked((int)(UsedCapacity / sizeof(T))));

        /// <summary>Views a range of complete unmanaged elements within the used bytes.</summary>
        /// <typeparam name="T">The type of element to read in native byte order.</typeparam>
        /// <param name="byteOffset">The byte offset from the beginning of the file mapping.</param>
        /// <param name="length">The number of elements in the view.</param>
        /// <returns>A read-only span over the requested elements.</returns>
        /// <remarks>Keep this mapping alive and open, and stop using the span before resizing or disposing the mapping.</remarks>
        /// <exception cref="ArgumentOutOfRangeException">The offset or length is negative, or the requested range exceeds the used bytes.</exception>
        public ReadOnlySpan<T> AsReadOnlySpan<T>(long byteOffset, int length) where T : unmanaged
        {
            ArgumentOutOfRangeException.ThrowIfNegative(byteOffset);
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            var size = Size;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(byteOffset, size);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((long)length, (size - byteOffset) / sizeof(T), nameof(length));
            return new ReadOnlySpan<T>((byte*)Pointer + byteOffset, length);
        }

        /// <summary>Flushes changes in the current writable view to the backing file.</summary>
        /// <remarks>Flushing a view alone does not guarantee durable storage of file data and metadata.</remarks>
        public void Flush()
        {
            Ensure.Always.NotDisposed(this);
            if (!IsReadOnly && _view is not null)
            {
                _mapper.Flush(_view);
            }
        }

        private void OpenReadOnly()
        {
            var fileHandle = File.OpenHandle(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            try
            {
                var capacity = RandomAccess.GetLength(fileHandle);
                if (capacity > 0)
                {
                    FileMapping.ValidateCapacity(capacity);
                    ReplaceView(_mapper.Map(fileHandle, capacity, FileAccess.Read));
                    _fileHandle = fileHandle;
                }
                InitializeReadOnlyCapacity(capacity);
            }
            finally
            {
                if (_fileHandle is null)
                {
                    fileHandle.Dispose();
                }
            }
        }

        private void ReplaceView(SafeBuffer? view)
        {
            var previous = _view;
            Pointer = view?.DangerousGetHandle() ?? IntPtr.Zero;
            _view = view;
            if (previous is not null)
            {
                _mapper.Unmap(previous);
            }
        }

        private void ResizeKeepingView(SafeFileHandle fileHandle, long fileLength, long oldCapacity, long capacity)
        {
            if (capacity > fileLength)
            {
                if (OperatingSystem.IsWindows() && !_checkedForSparseFile)
                {
                    WindowsSparseFile.TryEnable(fileHandle);
                    _checkedForSparseFile = true;
                }

                try
                {
                    RandomAccess.SetLength(fileHandle, capacity);
                }
                catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == UserMappedFileHResult)
                {
                    // Creating the larger Windows mapping can extend the file while a view is live.
                }
            }

            SafeBuffer? view = null;
            try
            {
                if (capacity > oldCapacity && _view is not null && _mapper is NativeMapper && NativeMapper.TryGrow(_view, capacity))
                {
                    Pointer = _view.DangerousGetHandle();
                    return;
                }
                if (capacity > 0)
                {
                    view = _mapper.Map(fileHandle, capacity, FileAccess.ReadWrite);
                }
                if (capacity < fileLength)
                {
                    RandomAccess.SetLength(fileHandle, capacity);
                }
            }
            catch (Exception resizeError)
            {
                if (view is not null)
                {
                    _mapper.Unmap(view);
                }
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
                                RandomAccess.SetLength(fileHandle, fileLength);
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
                RandomAccess.SetLength(fileHandle, newLength);
                if (newCapacity > 0)
                {
                    ReplaceView(_mapper.Map(fileHandle, newCapacity, FileAccess.ReadWrite));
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
                        ReplaceView(_mapper.Map(fileHandle, oldCapacity, FileAccess.ReadWrite));
                    }
                }
                catch (Exception restoreError)
                {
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
            if (newReservedCapacity > 0)
            {
                FileMapping.ValidateCapacity(newReservedCapacity);
            }

            var fileHandle = _fileHandle ??= File.OpenHandle(Path, FileMode.OpenOrCreate, FileAccess.ReadWrite);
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
            }
            finally
            {
                if (_view == null)
                {
                    _fileHandle = null;
                    _checkedForSparseFile = false;
                    fileHandle.Dispose();
                }
            }
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void DisposePointer(IntPtr pointer, long usedCapacity)
        {
            using var fileHandle = _fileHandle!;
            var view = _view!;
            _fileHandle = null;
            _view = null;
            _mapper.Unmap(view);
            if (!IsReadOnly)
            {
                RandomAccess.SetLength(fileHandle, usedCapacity);
            }
        }

        #endregion
    }
}
