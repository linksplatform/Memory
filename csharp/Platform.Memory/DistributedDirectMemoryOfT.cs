using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace Platform.Memory
{
    /// <summary>Stores an array of unmanaged elements in fixed-length, independently allocated segments.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <remarks>
    /// One owner controls the segment lengths and lifetime. Synchronize callers that mutate the array.
    /// Reacquire references and spans after growth, truncation, or a failed resize that could remap a segment.
    /// File segments can live on separate drives or file shares that support writable memory mapping.
    /// </remarks>
    public sealed class DistributedDirectMemory<T> : IRawMemory<T>, IDisposable where T : unmanaged
    {
        private static readonly unsafe int ElementSize = sizeof(T);

        private Func<int, IResizableDirectMemory> _factory;
        private readonly List<IResizableDirectMemory> _segments = new();
        private readonly HashSet<IResizableDirectMemory> _owned = new(ReferenceEqualityComparer.Instance);
        // Reserved segments after this prefix are empty and invisible to traversal.
        private int _active;
        private bool _changing;
        private bool _disposed;

        /// <summary>Creates an empty array with segments allocated on demand.</summary>
        /// <param name="segmentLength">The maximum number of elements per segment.</param>
        /// <param name="factory">Creates a new, empty, writable segment for the zero-based segment index.</param>
        public DistributedDirectMemory(long segmentLength, Func<int, IResizableDirectMemory> factory)
        {
            ArgumentNullException.ThrowIfNull(factory);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(segmentLength);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(segmentLength, (long)nint.MaxValue / ElementSize);
            SegmentLength = segmentLength;
            _factory = factory;
        }

        /// <summary>Gets or sets the factory used for future segments.</summary>
        public Func<int, IResizableDirectMemory> Factory
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _factory;
            }
            set
            {
                EnsureCanChange();
                ArgumentNullException.ThrowIfNull(value);
                _factory = value;
            }
        }

        /// <summary>Gets the maximum number of elements per segment.</summary>
        public long SegmentLength { get; }

        /// <summary>Gets the number of segments containing initialized elements.</summary>
        public int SegmentCount
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _active;
            }
        }

        /// <summary>Gets the number of initialized elements.</summary>
        public long Length => SegmentCount == 0 ? 0
            : (_active - 1L) * SegmentLength + _segments[_active - 1].UsedCapacity / ElementSize;

        /// <summary>Gets whether the array has any initialized elements.</summary>
        public bool IsEmpty => Length == 0;

        /// <summary>Gets a writable reference to one initialized element.</summary>
        /// <param name="index">The zero-based index of the initialized element.</param>
        /// <exception cref="ArgumentOutOfRangeException">The index is negative or at least <see cref="Length"/>.</exception>
        public ref T this[long index] => ref Slice(index, 1)[0];

        /// <summary>Adopts existing writable segments, such as mappings reopened from disk.</summary>
        /// <remarks>
        /// Each segment before the last nonempty segment must be full. Empty trailing segments are disposed.
        /// Ownership of the supplied segments transfers after validation.
        /// </remarks>
        [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
            Justification = "The factory selects the same element type as the generic constructor.")]
        public static DistributedDirectMemory<T> FromSegments(long segmentLength,
            IEnumerable<IResizableDirectMemory> segments, Func<int, IResizableDirectMemory> factory)
        {
            ArgumentNullException.ThrowIfNull(segments);
            var memory = new DistributedDirectMemory<T>(segmentLength, factory);
            memory._segments.AddRange(segments);
            foreach (var segment in memory._segments)
            {
                ArgumentNullException.ThrowIfNull(segment, nameof(segments));
            }
            var last = memory._segments.Count - 1;
            while (last >= 0 && memory._segments[last].UsedCapacity == 0)
            {
                last--;
            }
            for (int i = 0; i < memory._segments.Count; i++)
            {
                var segment = memory._segments[i];
                var bytes = segment.UsedCapacity;
                var length = bytes / ElementSize;
                if (!memory._owned.Add(segment) || segment.IsReadOnly || bytes % ElementSize != 0 ||
                    length > segmentLength || (i < last && length != segmentLength))
                {
                    throw new ArgumentException("Supply distinct, writable segments containing whole elements, with every segment before the last full.", nameof(segments));
                }
            }
            if (last >= 0 && last > (long.MaxValue - memory._segments[last].UsedCapacity / ElementSize) / segmentLength)
            {
                throw new CapacityOverflowException(nameof(segments), long.MaxValue);
            }
            try
            {
                while (memory._segments.Count > last + 1)
                {
                    memory.DropLastSegment();
                }
                memory._active = memory._segments.Count;
                return memory;
            }
            catch
            {
                memory.Dispose();
                throw;
            }
        }

        /// <summary>Creates an empty array that places new files across the directories in round-robin order.</summary>
        /// <param name="segmentLength">The maximum number of elements per file.</param>
        /// <param name="basePaths">Directories on local drives or mounted file shares.</param>
        /// <param name="namePrefix">A file name prefix that identifies this array in the directories.</param>
        [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
            Justification = "The factory selects the same element type as the generic constructor.")]
        public static DistributedDirectMemory<T> CreateFileBacked(long segmentLength, string[] basePaths, string namePrefix)
        {
            var files = new DistributedSegmentFiles(basePaths, namePrefix);
            return new DistributedDirectMemory<T>(segmentLength, files.Create);
        }

        /// <summary>Reopens a file-backed array with its recorded logical length.</summary>
        /// <remarks>Use the same element type, segment length, directory order, and prefix used to create it.</remarks>
        [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
            Justification = "The factory selects the same element type as the generic constructor.")]
        public static DistributedDirectMemory<T> OpenFiles(long segmentLength, string[] basePaths, string namePrefix, long length)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            var files = new DistributedSegmentFiles(basePaths, namePrefix);
            var memory = new DistributedDirectMemory<T>(segmentLength, files.Create);
            var count = memory.RequiredSegmentCount(length);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var path = files.GetPath(i);
                    var elements = Math.Min(segmentLength, length - i * segmentLength);
                    if (new FileInfo(path).Length != elements * ElementSize)
                    {
                        throw new IOException($"The segment file '{path}' does not match the recorded length.");
                    }
                    memory.EnsureCapacityForNextSegment();
                    memory.Add(new FileMappedResizableDirectMemory(path));
                }
                memory._active = memory._segments.Count;
                return memory;
            }
            catch
            {
                memory.Dispose();
                throw;
            }
        }

        /// <summary>Transfers ownership of the live segments and their factory to the caller.</summary>
        /// <remarks>The array is disposed by this operation. The caller must dispose the returned segments.</remarks>
        public (IResizableDirectMemory[] Segments, Func<int, IResizableDirectMemory> Factory) IntoParts()
        {
            EnsureCanChange();
            Truncate(Length);
            var segments = _segments.ToArray();
            _segments.Clear();
            _owned.Clear();
            _disposed = true;
            return (segments, _factory);
        }

        /// <summary>Gets the backing memory of one segment.</summary>
        /// <remarks>Leave its used length and ownership with this array. A reservation change can invalidate spans.</remarks>
        public IResizableDirectMemory GetSegment(int index)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, SegmentCount);
            return _segments[index];
        }

        /// <summary>Gets a writable view of the initialized elements in a segment.</summary>
        /// <remarks>For segments larger than a span, use <see cref="Slice"/> to access part of one.</remarks>
        public Span<T> GetChunk(int index)
        {
            var segment = GetSegment(index);
            return View(segment, 0, checked((int)(segment.UsedCapacity / ElementSize)));
        }

        /// <summary>Views the entire initialized array when it fits in one segment.</summary>
        /// <exception cref="NotSupportedException">The array spans multiple independent allocations.</exception>
        public Span<T> AsSpan() => SegmentCount switch
        {
            0 => Span<T>.Empty,
            1 => GetChunk(0),
            _ => throw new NotSupportedException("Use GetChunk or ForEachChunk for a multi-segment array.")
        };

        /// <summary>Gets a writable view of an initialized range contained in a single segment.</summary>
        public Span<T> Slice(long start, int length)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(start);
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            var available = Length;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(start, available);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((long)length, available - start, nameof(length));
            if (length == 0)
            {
                return Span<T>.Empty;
            }
            var (index, offset) = DistributedDirectMemory.Locate(start, SegmentLength);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((long)length, SegmentLength - offset, nameof(length));
            return View(_segments[(int)index], offset, length);
        }

        /// <summary>Copies the element at an index if it is in bounds.</summary>
        public bool TryGet(long index, out T value)
        {
            if ((ulong)index < (ulong)Length)
            {
                value = this[index];
                return true;
            }
            value = default;
            return false;
        }

        /// <summary>Enumerates the elements in forward order.</summary>
        public IEnumerable<T> Enumerate() => Enumerate(reverse: false);

        /// <summary>Enumerates the elements in forward or reverse order.</summary>
        public IEnumerable<T> Enumerate(bool reverse)
        {
            var length = Length;
            for (long i = 0; i < length; i++)
            {
                yield return this[reverse ? length - 1 - i : i];
            }
        }

        /// <summary>Visits writable chunks in forward segment order.</summary>
        public void ForEachChunk(SpanAction<T, int> action) => ForEachChunk(action, reverse: false);

        /// <summary>Visits writable chunks in forward or reverse segment order.</summary>
        /// <param name="action">Receives the chunk and its zero-based segment index. Leave the array length unchanged.</param>
        /// <param name="reverse">Whether to visit the last segment first.</param>
        public void ForEachChunk(SpanAction<T, int> action, bool reverse)
        {
            ArgumentNullException.ThrowIfNull(action);
            EnsureCanChange();
            _changing = true;
            try
            {
                for (int i = 0; i < _active; i++)
                {
                    var index = reverse ? _active - 1 - i : i;
                    action(GetChunk(index), index);
                }
            }
            finally
            {
                _changing = false;
            }
        }

        /// <summary>Appends elements initialized by a callback in segment order.</summary>
        /// <param name="count">The number of elements to append.</param>
        /// <param name="initialize">
        /// Initializes every element in the supplied writable span and receives its offset relative to this append.
        /// A very large segment can receive several spans. Leave the array length unchanged inside the callback.
        /// </param>
        /// <remarks>If a factory or initializer throws, the initialized chunks committed earlier remain accessible.</remarks>
        public void GrowSegments(long count, SpanAction<T, long> initialize)
        {
            ArgumentNullException.ThrowIfNull(initialize);
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            EnsureCanChange();
            var length = Length;
            if (count > long.MaxValue - length)
            {
                throw new CapacityOverflowException(nameof(count), count);
            }
            _ = RequiredSegmentCount(length + count);
            _changing = true;
            try
            {
                long done = 0;
                while (done < count)
                {
                    var offset = (length + done) % SegmentLength;
                    var index = offset == 0 ? _active : _active - 1;
                    var created = index == _segments.Count;
                    if (created)
                    {
                        CreateSegment();
                    }
                    var segment = _segments[index];
                    var take = (int)Math.Min(int.MaxValue, Math.Min(count - done, SegmentLength - offset));
                    try
                    {
                        segment.Reserve((long)take * ElementSize);
                        initialize(View(segment, offset, take), done);
                        ResizableDirectMemoryExtensions.SetUsedCapacityWithinReservation(segment, (offset + take) * ElementSize);
                    }
                    catch (Exception error) when (created)
                    {
                        try
                        {
                            DropLastSegment();
                        }
                        catch (Exception cleanupError)
                        {
                            throw new AggregateException(error, cleanupError);
                        }
                        throw;
                    }
                    _active = index + 1;
                    done += take;
                }
            }
            finally
            {
                _changing = false;
            }
        }

        /// <summary>Appends copies of a value.</summary>
        public void GrowFilled(long count, T value) => GrowSegments(count, (chunk, _) => chunk.Fill(value));

        /// <summary>Appends elements whose bytes are all zero.</summary>
        public void GrowZeroed(long count) => GrowSegments(count, ClearChunk);

        private static void ClearChunk(Span<T> chunk, long _) => chunk.Clear();

        /// <summary>Appends values produced by a factory receiving each new element's index in the array.</summary>
        public void GrowWith(long count, Func<long, T> factory)
        {
            ArgumentNullException.ThrowIfNull(factory);
            var start = Length;
            GrowSegments(count, (chunk, offset) =>
            {
                for (int i = 0; i < chunk.Length; i++)
                {
                    chunk[i] = factory(start + offset + i);
                }
            });
        }

        /// <summary>Appends a copy of the supplied elements, including a slice of this array.</summary>
        public unsafe void GrowFrom(ReadOnlySpan<T> source)
        {
            // Only the last existing segment can move. Keep a copy of aliases into that segment before reserving.
            if (Length % SegmentLength != 0 && !source.IsEmpty)
            {
                var last = _segments[_active - 1];
                fixed (T* start = source)
                {
                    if ((nuint)start - (nuint)last.Pointer < (nuint)last.ReservedCapacity)
                    {
                        source = source.ToArray();
                    }
                }
            }
            fixed (T* start = source)
            {
                var address = (nint)start;
                GrowSegments(source.Length, (chunk, offset) =>
                    new ReadOnlySpan<T>((T*)address + offset, chunk.Length).CopyTo(chunk));
            }
        }

        /// <summary>Appends one element.</summary>
        public void Push(T value) => GrowFilled(1, value);

        /// <inheritdoc/>
        public void Reserve(long additional)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(additional);
            EnsureCanChange();
            var length = Length;
            if (additional > long.MaxValue - length)
            {
                throw new CapacityOverflowException(nameof(additional), additional);
            }
            var count = RequiredSegmentCount(length + additional);
            _changing = true;
            try
            {
                for (int i = (int)(length / SegmentLength); i < count; i++)
                {
                    if (i == _segments.Count)
                    {
                        CreateSegment();
                    }
                    var end = Math.Min(SegmentLength, length + additional - i * SegmentLength);
                    var segment = _segments[i];
                    segment.Reserve(end * ElementSize - segment.UsedCapacity);
                }
            }
            finally
            {
                _changing = false;
            }
        }

        /// <inheritdoc/>
        public void ShrinkToFit()
        {
            EnsureCanChange();
            _changing = true;
            try
            {
                DropSpareSegments();
                foreach (var segment in _segments)
                {
                    segment.ShrinkToFit();
                }
            }
            finally
            {
                _changing = false;
            }
        }

        /// <inheritdoc/>
        public void Resize(long length, T fill)
        {
            if (length > Length)
            {
                GrowFilled(length - Length, fill);
            }
            else
            {
                TruncateCore(length, release: false);
            }
        }

        // Raw memory retains reservations on shrink and rolls back a failed initializer.
        // Direct segmented operations follow mem-rs and commit one chunk at a time.
        void IRawMemory<T>.GrowWith(long count, Func<long, T> factory)
        {
            EnsureCanChange();
            var start = Length;
            try
            {
                GrowWith(count, factory);
            }
            catch
            {
                TruncateCore(start, release: false);
                throw;
            }
        }

        void IRawMemory<T>.Shrink(long count) => ShrinkCore(count, release: false);
        void IRawMemory<T>.Truncate(long length) => TruncateCore(length, release: false);
        void IRawMemory<T>.Clear() => TruncateCore(0, release: false);

        /// <summary>Removes the requested number of elements from the end and releases any empty segments.</summary>
        public void Shrink(long count) => ShrinkCore(count, release: true);

        private void ShrinkCore(long count, bool release)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            var length = Length;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, length);
            TruncateCore(length - count, release);
        }

        /// <summary>Keeps at most the specified number of elements and releases any empty segments.</summary>
        public void Truncate(long length) => TruncateCore(length, release: true);

        private void TruncateCore(long length, bool release)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            EnsureCanChange();
            var current = Length;
            var count = RequiredSegmentCount(Math.Min(current, length));
            _changing = true;
            try
            {
                while (_active > count)
                {
                    _segments[_active - 1].Resize(0);
                    _active--;
                }
                if (count > 0 && length < current)
                {
                    _segments[count - 1].Resize((length - (count - 1L) * SegmentLength) * ElementSize);
                }
                if (release)
                {
                    DropSpareSegments();
                }
            }
            finally
            {
                _changing = false;
            }
        }

        /// <summary>Removes all elements and releases their segments.</summary>
        public void Clear() => Truncate(0);

        private void DropSpareSegments()
        {
            while (_segments.Count > _active)
            {
                DropLastSegment();
            }
        }

        /// <summary>Releases the owned segments and preserves their current used lengths on file backings.</summary>
        /// <exception cref="AggregateException">One or more backings failed to close or flush.</exception>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            EnsureCanChange();
            _disposed = true;
            List<Exception>? errors = null;
            while (_segments.Count > 0)
            {
                try
                {
                    DropLastSegment();
                }
                catch (Exception error)
                {
                    errors ??= new List<Exception>();
                    errors.Add(error);
                }
            }
            if (errors is not null)
            {
                // A failed backing-file flush must be visible to the caller.
#pragma warning disable S3877
                throw new AggregateException("One or more segments could not be disposed.", errors);
#pragma warning restore S3877
            }
        }

        private int RequiredSegmentCount(long length)
        {
            var count = length == 0 ? 0 : (length - 1) / SegmentLength + 1;
            if (count > Array.MaxLength)
            {
                throw new CapacityOverflowException(nameof(length), length);
            }
            return (int)count;
        }

        private void EnsureCapacityForNextSegment()
        {
            _segments.EnsureCapacity(_segments.Count + 1);
            _owned.EnsureCapacity(_segments.Count + 1);
        }

        private void CreateSegment()
        {
            EnsureCapacityForNextSegment();
            var segment = _factory(_segments.Count) ?? throw new InvalidOperationException("The factory returned no segment.");
            if (_owned.Contains(segment))
            {
                throw new InvalidOperationException("The factory returned a segment already owned by this array.");
            }
            try
            {
                if (segment.IsReadOnly || segment.UsedCapacity != 0)
                {
                    throw new InvalidOperationException("The factory must create an empty, writable segment.");
                }
            }
            catch
            {
                segment.Dispose();
                throw;
            }
            Add(segment);
        }

        private void Add(IResizableDirectMemory segment)
        {
            _segments.Add(segment);
            _owned.Add(segment);
        }

        private void DropLastSegment()
        {
            var segment = _segments[^1];
            _segments.RemoveAt(_segments.Count - 1);
            _owned.Remove(segment);
            segment.Dispose();
        }

        private void EnsureCanChange()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_changing)
            {
                throw new InvalidOperationException("The array cannot be changed from a segment callback.");
            }
        }

        private static unsafe Span<T> View(IResizableDirectMemory segment, long offset, int length)
        {
            return new Span<T>((T*)segment.Pointer + offset, length);
        }
    }

    internal sealed class DistributedSegmentFiles
    {
        private readonly string[] _paths;
        private readonly string _prefix;

        internal DistributedSegmentFiles(string[] basePaths, string namePrefix)
        {
            ArgumentNullException.ThrowIfNull(basePaths);
            ArgumentOutOfRangeException.ThrowIfZero(basePaths.Length, nameof(basePaths));
            ArgumentException.ThrowIfNullOrWhiteSpace(namePrefix);
            if (namePrefix.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || namePrefix.Contains('\\'))
            {
                throw new ArgumentException("The prefix must be a file name component.", nameof(namePrefix));
            }
            _prefix = namePrefix;
            _paths = Array.ConvertAll(basePaths, path =>
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(path, nameof(basePaths));
                return Path.GetFullPath(path);
            });
            foreach (var path in _paths)
            {
                Directory.CreateDirectory(path);
            }
        }

        internal string GetPath(int index) =>
            Path.Combine(_paths[index % _paths.Length], FormattableString.Invariant($"{_prefix}_segment_{index:D8}.dat"));

        internal IResizableDirectMemory Create(int index)
        {
            var path = GetPath(index);
            var file = new FileInfo(path);
            if (file.Exists && file.Length != 0)
            {
                throw new IOException($"Segment file '{path}' already holds data. Reopen the array with its recorded length.");
            }
            return new FileMappedResizableDirectMemory(path);
        }
    }
}
