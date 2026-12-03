using System;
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
    /// Read <see cref="ResizableDirectMemoryBase.Pointer"/> again after a successful resize or a failed
    /// truncation on Windows, where restoring the view can change its address.
    /// </remarks>
    public unsafe class FileMappedResizableDirectMemory : ResizableDirectMemoryBase
    {
        #region Fields
        private SafeFileHandle? _fileHandle;
        private MemoryMappedViewAccessor? _accessor;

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
        /// <param name="path"><para>An path to file.</para><para>Путь к файлу.</para></param>
        /// <param name="minimumReservedCapacity"><para>Minimum file size in bytes.</para><para>Минимальный размер файла в байтах.</para></param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FileMappedResizableDirectMemory(string path, long minimumReservedCapacity)
        {
            Ensure.Always.ArgumentNotEmptyAndNotWhiteSpace(path, nameof(path));
            Path = path;
            var size = FileHelpers.GetSize(path);
            var capacity = Math.Max(size, Math.Max(minimumReservedCapacity, MinimumCapacity));
            var remainder = capacity % MinimumCapacity;
            var padding = remainder == 0 ? 0 : MinimumCapacity - remainder;
            if (capacity > long.MaxValue - padding)
            {
                throw new OverflowException("Mapped file exceeds the maximum reserved capacity.");
            }
            ReservedCapacity = capacity + padding;
            UsedCapacity = size;
        }

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="FileMappedResizableDirectMemory"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="FileMappedResizableDirectMemory"/>.</para>
        /// </summary>
        /// <param name="path"><para>An path to file.</para><para>Путь к файлу.</para></param>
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
            // On Windows, creating the larger mapping extends the file while the old view is live.
            var extend = !OperatingSystem.IsWindows() && capacity > fileLength;
            if (extend)
            {
                RandomAccess.SetLength(fileHandle, capacity);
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
                if (extend)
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
        /// <include file='bin\Release\netstandard2.0\Platform.Memory.xml' path='doc/members/member[@name="M:Platform.Memory.ResizableDirectMemoryBase.OnReservedCapacityChanged(System.Int64,System.Int64)"]/*'/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
        {
            if (IntPtr.Size == 4 && newReservedCapacity > uint.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(newReservedCapacity));
            }

            var fileHandle = _fileHandle ??= File.OpenHandle(Path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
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
            finally
            {
                if (_accessor == null)
                {
                    _fileHandle = null;
                    fileHandle.Dispose();
                }
            }
        }

        /// <inheritdoc/>
        /// <include file='bin\Release\netstandard2.0\Platform.Memory.xml' path='doc/members/member[@name="M:Platform.Memory.ResizableDirectMemoryBase.DisposePointer(System.IntPtr,System.Int64)"]/*'/>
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
