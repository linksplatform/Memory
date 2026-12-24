using System;
using System.IO;
using System.Threading;

namespace Platform.Memory
{
    /// <summary>A stable virtual byte range that releases zero pages after each access.</summary>
    /// <remarks>Use one synchronous callback at a time. Pointers and references expire
    /// when the callback returns. File storage requires exclusive ownership.</remarks>
    public sealed class DynamicMemory : IDisposable
    {
        private static readonly int Page = Environment.SystemPageSize;
        private readonly VirtualMemoryReservation _region;
        private readonly FileStream? _file;
        private readonly Lock _gate = new();
        private bool _active;
        private bool _disposed;

        /// <summary>Reserves a byte limit for volatile memory.</summary>
        public DynamicMemory(long capacity) : this(capacity, null) { }

        /// <summary>Reserves a byte limit with optional persistent storage in a raw file.</summary>
        public DynamicMemory(long capacity, string? path)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(capacity, (long)nint.MaxValue - (Page - 1));
            Capacity = capacity;
            _region = NativeAnonymousMemory.ReserveAddressSpace(RoundUp(capacity));
            try
            {
                if (path != null)
                {
                    _file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
                    if (_file.Length > capacity)
                    {
                        throw new ArgumentException("File exceeds the virtual range.", nameof(path));
                    }
                    if (OperatingSystem.IsWindows())
                    {
                        WindowsSparseFile.TryEnable(_file.SafeFileHandle);
                    }
                }
            }
            catch
            {
                _file?.Dispose();
                _region.Dispose();
                throw;
            }
        }

        /// <summary>Gets the exact byte limit of the reservation.</summary>
        public long Capacity { get; }

        private static long RoundUp(long value) => (value + (Page - 1)) / Page * Page;

        /// <summary>Exposes a writable range, then reclaims zero pages or saves the file changes.</summary>
        public unsafe void Access(long offset, int length, Action<Span<byte>> action)
        {
            ArgumentNullException.ThrowIfNull(action);
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, Capacity);
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((long)length, Capacity - offset, nameof(length));
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_active)
                {
                    throw new InvalidOperationException("Nested access is unsafe.");
                }
                _active = true;
                try
                {
                    if (length == 0)
                    {
                        action(Span<byte>.Empty);
                        return;
                    }

                    var first = offset / Page * Page;
                    var end = RoundUp(offset + length);
                    _region.Commit(first, end - first);
                    var address = (byte*)_region.DangerousGetHandle();
                    var bytes = new Span<byte>(address + offset, length);
                    if (_file != null)
                    {
                        try
                        {
                            AccessFile(_file, offset, bytes, action);
                        }
                        finally
                        {
                            _region.Decommit(first, end - first);
                        }
                        return;
                    }

                    try
                    {
                        action(bytes);
                    }
                    finally
                    {
                        for (var start = first; start < end; start += Page)
                        {
                            if (!new ReadOnlySpan<byte>(address + start, Page).ContainsAnyExcept((byte)0))
                            {
                                _region.Decommit(start, Page);
                            }
                        }
                    }
                }
                finally
                {
                    _active = false;
                    if (_disposed)
                    {
                        Release();
                    }
                    GC.KeepAlive(_region);
                }
            }
        }

        private static void AccessFile(FileStream file, long offset, Span<byte> bytes, Action<Span<byte>> action)
        {
            var size = file.Length;
            var count = (int)Math.Clamp(size - offset, 0, bytes.Length);
            file.Position = offset;
            file.ReadExactly(bytes[..count]);
            bytes[count..].Clear();
            var previous = bytes[..count].LastIndexOfAnyExcept((byte)0) + 1;
            action(bytes);

            var used = bytes.LastIndexOfAnyExcept((byte)0) + 1;
            // Leave sparse gaps untouched. An imported file may already have a zero suffix.
            if (previous == 0 && used == 0)
            {
                return;
            }
            var trim = used < previous && (offset + bytes.Length >= size || FindEnd(file, size) <= offset + bytes.Length);
            var write = trim ? used : Math.Max(previous, used);
            if (write > 0)
            {
                file.Position = offset;
                file.Write(bytes[..write]);
                file.Flush();
            }
            if (trim)
            {
                file.SetLength(used == 0 ? FindEnd(file, offset) : offset + used);
            }
        }

        private static long FindEnd(FileStream file, long end)
        {
            Span<byte> buffer = stackalloc byte[4096];
            while (end > 0)
            {
                var chunk = buffer[..(int)Math.Min(end, buffer.Length)];
                end -= chunk.Length;
                file.Position = end;
                file.ReadExactly(chunk);
                var last = chunk.LastIndexOfAnyExcept((byte)0);
                if (last >= 0)
                {
                    return end + last + 1;
                }
            }
            return 0;
        }

        /// <summary>Releases the region and file after any active callback finishes.</summary>
        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                if (!_active)
                {
                    Release();
                }
            }
        }

        private void Release()
        {
            _region.Dispose();
            _file?.Dispose();
        }
    }
}
