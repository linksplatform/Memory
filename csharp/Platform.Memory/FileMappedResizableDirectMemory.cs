using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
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
    public unsafe class FileMappedResizableDirectMemory : ResizableDirectMemoryBase
    {
        #region Fields
        private const int UserMappedFileHResult = unchecked((int)0x800704C8);
        private SafeFileHandle? _fileHandle;
        private MemoryMappedViewAccessor? _accessor;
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
        /// <exception cref="CapacityOverflowException">
        /// <para>The page-rounded initial reservation exceeds the supported maximum for the mapping or backing file.</para>
        /// <para>Округлённая до целых страниц начальная ёмкость превышает предел отображения или файла.</para>
        /// </exception>
        /// <exception cref="AllocationException">
        /// <para>An I/O or memory allocation error occurred while opening or mapping the file.</para>
        /// <para>При открытии или отображении файла произошла ошибка ввода-вывода или выделения памяти.</para>
        /// </exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FileMappedResizableDirectMemory(string path, long minimumReservedCapacity)
        {
            Ensure.Always.ArgumentNotEmptyAndNotWhiteSpace(path, nameof(path));
            Path = path;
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

        #region Methods
        private static MemoryMappedViewAccessor CreateView(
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
                return accessor;
            }
            catch
            {
                Disposable.TryDisposeAndResetToDefault(ref accessor);
                throw;
            }
        }

        private static void ReleaseView(MemoryMappedViewAccessor? accessor)
        {
            if (accessor != null)
            {
                accessor.SafeMemoryMappedViewHandle.ReleasePointer();
                Disposable.TryDisposeAndResetToDefault(ref accessor);
            }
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
                if (OperatingSystem.IsWindows() && !_checkedForSparseFile)
                {
                    WindowsSparseFile.TryEnable(fileHandle);
                    _checkedForSparseFile = true;
                }

                try
                {
                    RandomAccess.SetLength(fileHandle, capacity);
                    extended = true;
                }
                catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == UserMappedFileHResult)
                {
                    // Creating the larger Windows mapping can extend the file while a view is live.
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
                    RandomAccess.SetLength(fileHandle, capacity);
                }
            }
            catch (Exception resizeError)
            {
                ReleaseView(accessor);
                if (extended)
                {
                    try
                    {
                        RandomAccess.SetLength(fileHandle, fileLength);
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
                RandomAccess.SetLength(fileHandle, newCapacity);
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
            if (IntPtr.Size == 4 && newReservedCapacity > uint.MaxValue)
            {
                throw new CapacityOverflowException(nameof(newReservedCapacity), newReservedCapacity);
            }

            var fileHandle = _fileHandle ??= File.OpenHandle(Path, FileMode.OpenOrCreate, FileAccess.ReadWrite);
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
            }
            catch (ArgumentOutOfRangeException error)
            {
                // The runtime can report native file-size limits as a range error for a valid byte count.
                throw new CapacityOverflowException(newReservedCapacity, error);
            }
            finally
            {
                if (_accessor == null)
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
            var accessor = _accessor;
            _fileHandle = null;
            _accessor = null;
            ReleaseView(accessor);
            RandomAccess.SetLength(fileHandle, usedCapacity);
        }

        #endregion
    }
}
