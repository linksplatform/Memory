using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Platform.Disposables;

namespace Platform.Memory
{
    /// <summary>Maps file views using the .NET memory-mapped file APIs.</summary>
    public sealed class MemoryMappedFileMapper : IMapper
    {
        /// <inheritdoc/>
        public SafeBuffer Map(SafeFileHandle fileHandle, long capacity, FileAccess access)
        {
            var fileLength = FileMapping.GetFileLength(fileHandle, capacity, access);
            var mappedAccess = access == FileAccess.Read ? MemoryMappedFileAccess.Read : MemoryMappedFileAccess.ReadWrite;
            using var mapping = MemoryMappedFile.CreateFromFile(fileHandle, null, Math.Max(fileLength, capacity),
                mappedAccess, HandleInheritability.None, leaveOpen: true);
            var accessor = mapping.CreateViewAccessor(0, capacity, mappedAccess);
            try
            {
                return new View(accessor, capacity);
            }
            catch
            {
                Disposable.TryDisposeAndResetToDefault(ref accessor);
                throw;
            }
        }

        /// <inheritdoc/>
        public void Unmap(SafeBuffer view) => GetView(view).Dispose();

        /// <inheritdoc/>
        public void Flush(SafeBuffer view) => GetView(view).Flush();

        /// <inheritdoc/>
        public void Flush(SafeBuffer view, long offset, long length)
        {
            var mappedView = GetView(view);
            FileMapping.FlushRange(mappedView, offset, length, mappedView.CanWrite);
        }

        private static View GetView(SafeBuffer view) => view as View ??
            throw new ArgumentException("The view belongs to a different mapping backend.", nameof(view));

        private sealed unsafe class View : SafeBuffer
        {
            private readonly MemoryMappedViewAccessor _accessor;

            internal View(MemoryMappedViewAccessor accessor, long capacity) : base(ownsHandle: true)
            {
                Initialize((ulong)capacity);
                byte* address = null;
                accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref address);
                _accessor = accessor;
                SetHandle((IntPtr)(address + accessor.PointerOffset));
            }

            internal void Flush()
            {
                ObjectDisposedException.ThrowIf(IsClosed, this);
                if (_accessor.CanWrite)
                {
                    _accessor.Flush();
                }
            }

            internal bool CanWrite => _accessor.CanWrite;

            protected override bool ReleaseHandle()
            {
                var accessor = _accessor;
                var view = accessor.SafeMemoryMappedViewHandle;
                // Close the handle first to skip the accessor's implicit flush.
                view.Dispose();
                view.ReleasePointer();
                Disposable.TryDisposeAndResetToDefault(ref accessor);
                return true;
            }
        }
    }
}
