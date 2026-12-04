using System;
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
        SafeBuffer Map(SafeFileHandle fileHandle, long capacity, FileAccess access);

        /// <summary>Closes the view and releases its address range without changing the file length.</summary>
        /// <remarks>Unmapping a view returned by this mapper must be safe to repeat and must not throw.</remarks>
        /// <param name="view">A buffer returned by this mapper.</param>
        void Unmap(SafeBuffer view);

        /// <summary>Flushes changes in a writable view to the underlying file.</summary>
        /// <remarks>Flushing a view alone does not guarantee durable storage of file data and metadata.</remarks>
        /// <param name="view">A live buffer returned by this mapper.</param>
        void Flush(SafeBuffer view);
    }

    internal static class FileMapping
    {
        internal static void ValidateAccess(FileAccess access)
        {
            if (access is not (FileAccess.Read or FileAccess.ReadWrite))
            {
                throw new ArgumentOutOfRangeException(nameof(access), "A file mapping requires read or read/write access.");
            }
        }

        internal static void ValidateCapacity(long capacity)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
            if ((ulong)capacity >= (ulong)nuint.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "The view exceeds the process address space.");
            }
        }

        internal static long GetFileLength(SafeFileHandle fileHandle, long capacity, FileAccess access)
        {
            ArgumentNullException.ThrowIfNull(fileHandle);
            ValidateCapacity(capacity);
            ValidateAccess(access);
            var fileLength = RandomAccess.GetLength(fileHandle);
            if (capacity > fileLength && !(OperatingSystem.IsWindows() && access == FileAccess.ReadWrite))
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "The view exceeds the length of the file.");
            }
            return fileLength;
        }
    }
}
