using BenchmarkDotNet.Attributes;

namespace Platform.Memory.Benchmarks;

[MemoryDiagnoser]
public class FileGrowthBenchmarks
{
    private ulong[] _zeros = null!;

    [Params(100, 1_000, 10_000, 100_000)]
    public int ElementCount { get; set; }

    [GlobalSetup]
    public void SetUp() => _zeros = new ulong[ElementCount];

    [Benchmark(Baseline = true)]
    public long Mapped()
    {
        using var directory = new BenchmarkDirectory();
        using var storage = new FileMappedResizableDirectMemory(directory.FilePath("mapped.bin"));
        var memory = storage.AsRawMemory<ulong>();
        memory.GrowZeroed(ElementCount);
        return memory.Length;
    }

    [Benchmark]
    public long FileArray()
    {
        using var directory = new BenchmarkDirectory();
        using var file = new FileStream(directory.FilePath("array.bin"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, bufferSize: 1, FileOptions.RandomAccess);
        using var memory = new FileArrayMemory<ulong>(file);
        memory.Write(0, _zeros);
        file.Flush(flushToDisk: true);
        return memory.Length;
    }

    [Benchmark]
    public async Task<long> AsyncMapped()
    {
        using var directory = new BenchmarkDirectory();
        using var storage = new FileMappedResizableDirectMemory(directory.FilePath("async.bin"));
        var memory = storage.AsRawMemory<ulong>();
        await Task.Run(() => memory.GrowFilled(ElementCount, 42));
        return await Task.Run(() => memory.Length);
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
        storage.ReservedCapacity = bytes;
        storage.UsedCapacity = bytes;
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
