using BenchmarkDotNet.Attributes;

namespace Platform.Memory.Benchmarks;

[MemoryDiagnoser]
public class FileGrowthBenchmarks
{
    private ulong[] _values = null!;

    [Params(100, 1_000, 10_000, 100_000)]
    public int ElementCount { get; set; }

    [GlobalSetup]
    public void SetUp()
    {
        _values = new ulong[ElementCount];
        _values.AsSpan().Fill(42);
    }

    [Benchmark(Baseline = true)]
    public long Mapped()
    {
        using var directory = new BenchmarkDirectory();
        using var storage = new FileMappedResizableDirectMemory(directory.FilePath("mapped.bin"));
        var memory = storage.AsRawMemory<ulong>();
        memory.GrowFilled(ElementCount, 42);
        return memory.Length;
    }

    [Benchmark]
    public long FileArray()
    {
        using var directory = new BenchmarkDirectory();
        using var file = new FileStream(directory.FilePath("array.bin"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, bufferSize: 1, FileOptions.RandomAccess);
        using var memory = new FileArrayMemory<ulong>(file);
        memory.Write(0, _values);
        file.Flush(flushToDisk: true);
        return memory.Length;
    }

    [Benchmark]
    public async Task<long> AsyncMapped()
    {
        using var directory = new BenchmarkDirectory();
        await using var memory = await AsyncMemory<ulong>.CreateAsync(
            () => new FileMappedResizableDirectMemory(directory.FilePath("async.bin")));
        await memory.GrowAsync(ElementCount, 42);
        return await memory.GetLengthAsync();
    }
}

[MemoryDiagnoser]
public class SparseGrowthBenchmarks
{
    [Params(16, 64)]
    public int Mebibytes { get; set; }

    [Benchmark(Baseline = true)]
    public long Mapped()
    {
        using var directory = new BenchmarkDirectory();
        using var storage = new FileMappedResizableDirectMemory(directory.FilePath("mapped.bin"))
        {
            FlushOnDispose = false
        };
        var bytes = Mebibytes * 1024L * 1024;
        storage.Resize(bytes);
        var memory = storage.AsRawMemory<ulong>();
        memory.AsSpan()[^1] = 42;
        return memory.Length;
    }

    [Benchmark]
    public long FileArray()
    {
        using var directory = new BenchmarkDirectory();
        using var memory = new FileArrayMemory<ulong>(directory.FilePath("array.bin"));
        var elements = Mebibytes * 1024L * 1024 / sizeof(ulong);
        memory[elements - 1] = 42;
        return memory.Length;
    }
}
