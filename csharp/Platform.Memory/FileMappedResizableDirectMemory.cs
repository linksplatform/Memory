using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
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
    /// </remarks>
    public unsafe class FileMappedResizableDirectMemory : ResizableDirectMemoryBase
    {
        #region Fields
        private MemoryMappedFile? _file;
        private MemoryMappedViewAccessor? _accessor;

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
        {
            Ensure.Always.ArgumentNotEmptyAndNotWhiteSpace(path, nameof(path));
            Path = path;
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
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void MapFile(long capacity)
        {
            if (Pointer != IntPtr.Zero)
            {
                return;
            }
            _file = MemoryMappedFile.CreateFromFile(Path, FileMode.OpenOrCreate, mapName: null, capacity, MemoryMappedFileAccess.ReadWrite);
            _accessor = _file.CreateViewAccessor();
            byte* pointer = null;
            _accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
            Pointer = new IntPtr(pointer);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void UnmapFile()
        {
            if (UnmapFile(Pointer))
            {
                Pointer = IntPtr.Zero;
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool UnmapFile(IntPtr pointer)
        {
            if (pointer == IntPtr.Zero)
            {
                return false;
            }
            if (_accessor != null)
            {
                _accessor.SafeMemoryMappedViewHandle.ReleasePointer();
                Disposable.TryDisposeAndResetToDefault(ref _accessor);
            }
            Disposable.TryDisposeAndResetToDefault(ref _file);
            return true;
        }

        #endregion

        #region ResizableDirectMemoryBase Methods

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
        {
            UnmapFile();
            FileHelpers.SetSize(Path, newReservedCapacity);
            if (newReservedCapacity != 0)
            {
                MapFile(newReservedCapacity);
            }
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void DisposePointer(IntPtr pointer, long usedCapacity)
        {
            if (UnmapFile(pointer))
            {
                FileHelpers.SetSize(Path, usedCapacity);
            }
        }

        #endregion
    }
}
