using BenchmarkDotNet.Attributes;

namespace Platform.Memory.Benchmarks;

[MemoryDiagnoser]
public class PersistenceBenchmarks
{
    [Params(1_000, 10_000)]
    public int ElementCount { get; set; }

    [Benchmark(Baseline = true)]
    public long Mapped()
    {
        using var directory = new BenchmarkDirectory();
        using var storage = new FileMappedResizableDirectMemory(directory.FilePath("mapped.bin"));
        var memory = storage.AsRawMemory<ulong>();
        memory.GrowZeroed(ElementCount);
        MemoryAccessBenchmarks.WriteSequence(memory.AsSpan());
        return memory.Length;
    }

    [Benchmark]
    public async Task<long> AsyncMapped()
    {
        using var directory = new BenchmarkDirectory();
        await using var memory = await AsyncMemory<ulong>.CreateAsync(
            () => new FileMappedResizableDirectMemory(directory.FilePath("async.bin")));
        await memory.GrowAsync(ElementCount);
        var element = new ulong[1];
        for (var index = 0; index < ElementCount; index++)
        {
            element[0] = (ulong)index;
            await memory.WriteAsync(index, element);
        }
        return await memory.GetLengthAsync();
    }
}

[MemoryDiagnoser]
public class ReopenBenchmarks
{
    private BenchmarkDirectory _directory = null!;
    private string _path = null!;

    [Params(1_000, 10_000, 100_000)]
    public int ElementCount { get; set; }

    [GlobalSetup]
    public void SetUp()
    {
        _directory = new BenchmarkDirectory();
        _path = _directory.FilePath("persisted.bin");
        using var storage = new FileMappedResizableDirectMemory(_path);
        var memory = storage.AsRawMemory<ulong>();
        memory.GrowZeroed(ElementCount);
        MemoryAccessBenchmarks.WriteSequence(memory.AsSpan());
    }

    [GlobalCleanup]
    public void CleanUp() => _directory?.Dispose();

    [Benchmark(Baseline = true)]
    public ulong Mapped()
    {
        using var memory = new FileMappedResizableDirectMemory(_path, FileAccess.Read);
        return memory.AsReadOnlySpan<ulong>()[ElementCount - 1];
    }

    [Benchmark]
    public ulong FileArray()
    {
        using var memory = new FileArrayMemory<ulong>(File.OpenRead(_path));
        return memory[ElementCount - 1];
    }
}
