using BenchmarkDotNet.Attributes;

namespace Platform.Memory.Benchmarks;

[MemoryDiagnoser]
public class MemoryAccessBenchmarks
{
    private BenchmarkDirectory _directory = null!;
    private HeapResizableDirectMemory _heapStorage = null!;
    private FileMappedResizableDirectMemory _mappedStorage = null!;
    private IRawMemory<ulong> _heap = null!;
    private IRawMemory<ulong> _mapped = null!;
    private AsyncMemory<ulong> _asyncMapped = null!;
    private FileArrayMemory<ulong> _file = null!;
    private ulong[] _sequence = null!;
    private int _index;

    [Params(1_000, 10_000, 100_000)]
    public int ElementCount { get; set; }

    [GlobalSetup]
    public async Task SetUp()
    {
        _directory = new BenchmarkDirectory();

        _heapStorage = new HeapResizableDirectMemory();
        _heap = _heapStorage.AsRawMemory<ulong>();
        _heap.GrowFilled(ElementCount, 42);

        _mappedStorage = new FileMappedResizableDirectMemory(_directory.FilePath("mapped.bin"))
        {
            FlushOnDispose = false
        };
        _mapped = _mappedStorage.AsRawMemory<ulong>();
        _mapped.GrowFilled(ElementCount, 42);

        _asyncMapped = await AsyncMemory<ulong>.CreateAsync(
            () => new FileMappedResizableDirectMemory(_directory.FilePath("async.bin")) { FlushOnDispose = false });
        await _asyncMapped.GrowAsync(ElementCount, 42);

        _file = new FileArrayMemory<ulong>(_directory.FilePath("array.bin"));
        var initial = new ulong[ElementCount];
        initial.AsSpan().Fill(42);
        _file.Write(0, initial);

        _sequence = new ulong[ElementCount];
        WriteSequence(_sequence);
    }

    [GlobalCleanup]
    public async Task CleanUp()
    {
        if (_asyncMapped is not null) { await _asyncMapped.DisposeAsync(); }
        _file?.Dispose();
        _mappedStorage?.Dispose();
        _heapStorage?.Dispose();
        _directory?.Dispose();
    }

    [Benchmark]
    public ulong HeapRandomRead() => _heap.AsSpan()[NextIndex()];

    [Benchmark]
    public ulong MappedRandomRead() => _mapped.AsSpan()[NextIndex()];

    [Benchmark]
    public ulong FileArrayRandomRead() => _file[NextIndex()];

    [Benchmark]
    public async ValueTask<ulong> AsyncMappedRandomRead() => (await _asyncMapped.ReadAsync(NextIndex(), 1))[0];

    [Benchmark]
    public void HeapRandomWrite()
    {
        var index = NextIndex();
        _heap.AsSpan()[index] = (ulong)index;
    }

    [Benchmark]
    public void MappedRandomWrite()
    {
        var index = NextIndex();
        _mapped.AsSpan()[index] = (ulong)index;
    }

    [Benchmark]
    public void FileArrayRandomWrite()
    {
        var index = NextIndex();
        _file[index] = (ulong)index;
    }

    [Benchmark]
    public void HeapSequentialWrite() => WriteSequence(_heap.AsSpan());

    [Benchmark]
    public void MappedSequentialWrite() => WriteSequence(_mapped.AsSpan());

    [Benchmark]
    public void FileArraySequentialSpanWrite() => _file.Write(0, _sequence);

    [Benchmark]
    public void FileArraySequentialIndexedWrite()
    {
        for (var index = 0; index < ElementCount; index++)
        {
            _file[index] = (ulong)index;
        }
    }

    // Use the same index recurrence as the Criterion random-read cases.
    private int NextIndex()
    {
        _index = (int)(((ulong)_index * 1_103_515_245 + 12_345) % (ulong)ElementCount);
        return _index;
    }

    internal static void WriteSequence(Span<ulong> elements)
    {
        for (var index = 0; index < elements.Length; index++)
        {
            elements[index] = (ulong)index;
        }
    }
}
