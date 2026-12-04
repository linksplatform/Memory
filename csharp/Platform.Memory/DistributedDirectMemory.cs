using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace Platform.Memory
{
    /// <summary>Provides byte and per-segment pointer access to files distributed across drives or writable file shares.</summary>
    /// <remarks>
    /// Reservations define the addressable byte range. Files are mapped when a write, resize, or pointer access
    /// reaches them. Keep one owner per file set and reacquire pointers after resizing or disposing the memory.
    /// </remarks>
    public sealed class DistributedDirectMemory : IDisposable
    {
        /// <summary>Gets the system page size, the minimum size for file segments.</summary>
        public static readonly long MinimumCapacity = ResizableDirectMemoryBase.MinimumCapacity;

        private readonly DistributedSegmentFiles _files;
        private readonly DistributedDirectMemory<byte> _storage;
        private long _reserved;
        private long _used;
        private bool _disposed;

        /// <summary>Creates an empty byte array over files placed round-robin in the specified directories.</summary>
        /// <param name="basePaths">Directories in placement order.</param>
        /// <param name="namePrefix">A prefix that identifies this array's files.</param>
        /// <param name="segmentSize">The segment size in bytes, with a minimum of one system page.</param>
        /// <param name="minimumReservedCapacity">The initial logical reservation, with a minimum of one system page.</param>
        public DistributedDirectMemory(string[] basePaths, string namePrefix, long segmentSize, long minimumReservedCapacity)
        {
            _files = new DistributedSegmentFiles(basePaths, namePrefix);
            _storage = new DistributedDirectMemory<byte>(Math.Max(segmentSize, MinimumCapacity), _files.Create);
            SetReservation(Math.Max(minimumReservedCapacity, MinimumCapacity));
        }

        /// <summary>Uses sixteen pages per segment and reserves one page initially.</summary>
        public DistributedDirectMemory(string[] basePaths, string namePrefix)
            : this(basePaths, namePrefix, MinimumCapacity * 16, MinimumCapacity)
        {
        }

        /// <summary>Splits a nonnegative index into a segment index and an offset within the segment.</summary>
        public static (long SegmentIndex, long Offset) Locate(long index, long segmentLength)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(segmentLength);
            return Math.DivRem(index, segmentLength);
        }

        /// <summary>Gets or sets the logical byte reservation.</summary>
        public long ReservedCapacity
        {
            get
            {
                EnsureOpen();
                return _reserved;
            }
            set => SetReservation(value);
        }

        /// <summary>Gets or sets the used byte count within the reservation.</summary>
        public long UsedCapacity
        {
            get
            {
                EnsureOpen();
                return _used;
            }
            set
            {
                EnsureOpen();
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                if (value > _reserved)
                {
                    throw new OverGrowException(value - _used, _reserved - _used, nameof(value), value);
                }
                MapThrough(value);
                _used = value;
            }
        }

        /// <summary>Gets the used byte count.</summary>
        public long Size => UsedCapacity;

        /// <summary>Gets the first segment's address, or zero when there is no reservation.</summary>
        /// <remarks>Only the first segment is reachable by advancing this address.</remarks>
        [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Preserves the byte API.")]
        public IntPtr Pointer => ReservedCapacity == 0 ? IntPtr.Zero : GetPointerAt(0);

        /// <summary>Makes room for additional bytes beyond the used length.</summary>
        public void Reserve(long additional)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(additional);
            var used = UsedCapacity;
            if (additional > long.MaxValue - used)
            {
                throw new CapacityOverflowException(nameof(additional), additional);
            }
            if (used + additional > _reserved)
            {
                SetReservation(used + additional);
            }
        }

        /// <summary>Sets the used byte count, extending the reservation if needed.</summary>
        public void Resize(long size)
        {
            EnsureOpen();
            ArgumentOutOfRangeException.ThrowIfNegative(size);
            if (size > _reserved)
            {
                ValidateReservation(size);
                MapThrough(size);
                _reserved = size;
            }
            UsedCapacity = size;
        }

        /// <summary>Releases the unused portion of the reservation.</summary>
        public void ShrinkToFit() => SetReservation(UsedCapacity);

        /// <summary>Gets an address within one segment at an absolute byte offset in the reservation.</summary>
        public unsafe IntPtr GetPointerAt(long absoluteOffset)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(absoluteOffset);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(absoluteOffset, ReservedCapacity);
            var (index, offset) = Locate(absoluteOffset, _storage.SegmentLength);
            // Map the accessible range in this segment so callers can use it without another reservation change.
            MapThrough(absoluteOffset + Math.Min(_storage.SegmentLength - offset, _reserved - absoluteOffset));
            return (IntPtr)((byte*)_storage.GetSegment((int)index).Pointer + offset);
        }

        /// <summary>Copies used bytes into a buffer, including across segment boundaries.</summary>
        public void ReadBytes(long absoluteOffset, byte[] buffer, int bufferOffset, int count)
        {
            ValidateBuffer(buffer, bufferOffset, count);
            ValidateRange(absoluteOffset, count, UsedCapacity);
            Transfer(absoluteOffset, buffer.AsSpan(bufferOffset, count), write: false);
        }

        /// <summary>Copies bytes from a buffer, growing the used length within the reservation.</summary>
        public void WriteBytes(long absoluteOffset, byte[] buffer, int bufferOffset, int count)
        {
            ValidateBuffer(buffer, bufferOffset, count);
            ValidateRange(absoluteOffset, count, ReservedCapacity);
            if (count != 0)
            {
                MapThrough(absoluteOffset + count);
                Transfer(absoluteOffset, buffer.AsSpan(bufferOffset, count), write: true);
                _used = Math.Max(_used, absoluteOffset + count);
            }
        }

        /// <summary>Closes the mapped files, retaining the used bytes.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            try
            {
                TrimStorage(_used);
            }
            finally
            {
                _storage.Dispose();
            }
        }

        private void SetReservation(long value)
        {
            EnsureOpen();
            ValidateReservation(value);
            if (value < _used)
            {
                throw new CapacityBelowUsedException(nameof(value), value, _used);
            }
            if (value < _reserved)
            {
                TrimStorage(value);
            }
            _reserved = value;
        }

        private void ValidateReservation(long value)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (value > 0 && (value - 1) / _storage.SegmentLength >= Array.MaxLength)
            {
                throw new CapacityOverflowException(nameof(value), value);
            }
        }

        private void MapThrough(long length)
        {
            if (length > _storage.Length)
            {
                _storage.GrowZeroed(length - _storage.Length);
            }
        }

        private void TrimStorage(long length)
        {
            var count = _storage.SegmentCount;
            _storage.Truncate(length);
            for (int i = _storage.SegmentCount; i < count; i++)
            {
                File.Delete(_files.GetPath(i));
            }
        }

        private void Transfer(long offset, Span<byte> buffer, bool write)
        {
            while (!buffer.IsEmpty)
            {
                var count = (int)Math.Min(buffer.Length, _storage.SegmentLength - offset % _storage.SegmentLength);
                var mapped = _storage.Slice(offset, count);
                if (write)
                {
                    buffer[..count].CopyTo(mapped);
                }
                else
                {
                    mapped.CopyTo(buffer);
                }
                buffer = buffer[count..];
                offset += count;
            }
        }

        private static void ValidateBuffer(byte[] buffer, int bufferOffset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            ArgumentOutOfRangeException.ThrowIfNegative(bufferOffset);
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(bufferOffset, buffer.Length);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, buffer.Length - bufferOffset);
        }

        private static void ValidateRange(long absoluteOffset, int count, long capacity)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(absoluteOffset);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(absoluteOffset, capacity);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((long)count, capacity - absoluteOffset, nameof(count));
        }

        private void EnsureOpen() => ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
