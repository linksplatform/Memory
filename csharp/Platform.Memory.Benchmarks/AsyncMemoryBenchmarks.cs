using BenchmarkDotNet.Attributes;

namespace Platform.Memory.Benchmarks;

// Reuse open backends so access, resize, and flush measure operation dispatch separately from creation.
[MemoryDiagnoser]
public class AsyncMemoryBenchmarks
{
    private BenchmarkDirectory _directory = null!;
    private FileMappedResizableDirectMemory _storage = null!;
    private IRawMemory<ulong> _sync = null!;
    private AsyncMemory<ulong> _async = null!;
    private ulong[] _values = null!;

    [Params(1, 1_000)]
    public int ElementCount { get; set; }

    [GlobalSetup]
    public async Task SetUp()
    {
        _directory = new BenchmarkDirectory();
        _storage = new FileMappedResizableDirectMemory(_directory.FilePath("sync.bin")) { FlushOnDispose = false };
        _sync = _storage.AsRawMemory<ulong>();
        _async = await AsyncMemory<ulong>.CreateAsync(
            () => new FileMappedResizableDirectMemory(_directory.FilePath("async.bin")) { FlushOnDispose = false });
        _sync.GrowFilled(ElementCount, 42);
        await _async.GrowAsync(ElementCount, 42);
        _values = new ulong[ElementCount];
        _values.AsSpan().Fill(17);
    }

    [Benchmark]
    public ulong[] Read() => _sync.Slice(0, ElementCount).ToArray();

    [Benchmark]
    public ValueTask<ulong[]> ReadAsync() => _async.ReadAsync(0, ElementCount);

    [Benchmark]
    public void Write() => _values.AsSpan().CopyTo(_sync.Slice(0, ElementCount));

    [Benchmark]
    public ValueTask WriteAsync() => _async.WriteAsync(0, _values);

    [Benchmark]
    public void Resize()
    {
        _sync.Resize(0, 0);
        _sync.Resize(ElementCount, 42);
    }

    [Benchmark]
    public async ValueTask ResizeAsync()
    {
        await _async.ResizeAsync(0);
        await _async.ResizeAsync(ElementCount, 42);
    }

    [Benchmark]
    public void Flush() => _storage.Flush();

    [Benchmark]
    public ValueTask FlushAsync() => _async.FlushAsync();

    [GlobalCleanup]
    public async Task CleanUp()
    {
        if (_async is not null) { await _async.DisposeAsync(); }
        _storage?.Dispose();
        _directory?.Dispose();
    }
}
