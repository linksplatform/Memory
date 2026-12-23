using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using BclNativeMemory = System.Runtime.InteropServices.NativeMemory;

namespace Platform.Memory.Benchmarks;

[MemoryDiagnoser]
public class HeapGrowthBenchmarks
{
    [Params(100, 1_000, 10_000, 100_000)]
    public int ElementCount { get; set; }

    [Benchmark(Baseline = true)]
    public long ResizableHeap()
    {
        using var storage = new HeapResizableDirectMemory();
        var memory = storage.AsRawMemory<ulong>();
        memory.GrowFilled(ElementCount, 42);
        return memory.Length;
    }

    [Benchmark]
    public ulong[] ManagedHeap()
    {
        var elements = new ulong[ElementCount];
        elements.AsSpan().Fill(42);
        return elements;
    }

    [Benchmark]
    public unsafe ulong NativeMemory()
    {
        var pointer = BclNativeMemory.AllocZeroed((nuint)ElementCount, sizeof(ulong));
        try
        {
            var elements = new Span<ulong>(pointer, ElementCount);
            elements.Fill(42);
            return elements[^1];
        }
        finally
        {
            BclNativeMemory.Free(pointer);
        }
    }

    [Benchmark]
    public unsafe ulong MarshalHeap()
    {
        var pointer = Marshal.AllocHGlobal(ElementCount * sizeof(ulong));
        try
        {
            var elements = new Span<ulong>((void*)pointer, ElementCount);
            elements.Clear();
            elements.Fill(42);
            return elements[^1];
        }
        finally
        {
            Marshal.FreeHGlobal(pointer);
        }
    }
}

[MemoryDiagnoser]
public class GrowShrinkBenchmarks
{
    [Params(100, 1_000, 10_000)]
    public int ElementCount { get; set; }

    [Benchmark]
    public long ResizableHeap()
    {
        using var storage = new HeapResizableDirectMemory();
        var memory = storage.AsRawMemory<ulong>();
        memory.GrowFilled(ElementCount, 1);
        memory.Shrink(ElementCount / 2);
        memory.ShrinkToFit();
        memory.GrowFilled(ElementCount, 2);
        return memory.Length;
    }
}
