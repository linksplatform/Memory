using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Platform.Memory
{
    /// <summary>Maps file contents into memory and manages the resulting views.</summary>
    /// <remarks>
    /// A mapper can own multiple live views, including multiple views of the same file.
    /// Callers must coordinate operations on each view with its unmapping and with file truncation.
    /// </remarks>
    public interface IMapper
    {
        /// <summary>Maps a contiguous region from the start of an open file.</summary>
        /// <param name="fileHandle">The caller-owned file handle with the requested access.</param>
        /// <param name="capacity">
        /// The positive view length in bytes. The file must contain at least this many bytes.
        /// On Windows, a writable mapping may extend the file to this length.
        /// </param>
        /// <param name="access">Either <see cref="FileAccess.Read"/> or <see cref="FileAccess.ReadWrite"/>.</param>
        /// <returns>An initialized buffer that owns the view and starts at file offset zero.</returns>
        /// <exception cref="CapacityOverflowException">The view length exceeds the process address space.</exception>
        SafeBuffer Map(SafeFileHandle fileHandle, long capacity, FileAccess access);

        /// <summary>Closes the view and releases its address range without changing the file length.</summary>
        /// <remarks>Unmapping a view returned by this mapper must be safe to repeat and must not throw or explicitly flush it.</remarks>
        /// <param name="view">A buffer returned by this mapper.</param>
        void Unmap(SafeBuffer view);

        /// <summary>Flushes changes in a writable view to the underlying file.</summary>
        /// <remarks>Flushing a view alone does not guarantee durable storage of file data and metadata.</remarks>
        /// <param name="view">A live buffer returned by this mapper.</param>
        void Flush(SafeBuffer view);

        /// <summary>Flushes a byte range of a writable view.</summary>
        /// <remarks>A backend may flush the entire view if it does not support range flushing.</remarks>
        /// <param name="view">A live buffer returned by this mapper.</param>
        /// <param name="offset">The byte offset from the beginning of the view.</param>
        /// <param name="length">The number of bytes to flush.</param>
        void Flush(SafeBuffer view, long offset, long length)
        {
            if (FileMapping.HasFlushRange(view, offset, length))
            {
                Flush(view);
            }
        }
    }
}
