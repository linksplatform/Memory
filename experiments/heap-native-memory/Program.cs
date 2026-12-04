using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;
using Platform.Memory;

BenchmarkSwitcher.FromAssembly(typeof(HeapBenchmarks).Assembly).Run(args);

[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public unsafe class HeapBenchmarks
{
    private const int GrowthBatchSize = 16;
    private readonly ResizableDirectMemoryBase[] _buffers = new ResizableDirectMemoryBase[GrowthBatchSize];

    [Params(4 * 1024, 4 * 1024 * 1024)]
    public int ByteCount { get; set; }

    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Allocate")]
    public void MarshalAllocate()
    {
        using var buffer = new MarshalHeap(ByteCount);
    }

    [Benchmark]
    [BenchmarkCategory("Allocate")]
    public void NativeAllocate()
    {
        using var buffer = new HeapResizableDirectMemory(ByteCount);
    }

    [Benchmark(Baseline = true)]
    [BenchmarkCategory("AllocateAndOverwrite")]
    public void MarshalAllocateAndOverwrite()
    {
        using var buffer = new MarshalHeap(ByteCount);
        new Span<byte>((void*)buffer.Pointer, ByteCount).Fill(0x5a);
    }

    [Benchmark]
    [BenchmarkCategory("AllocateAndOverwrite")]
    public void NativeAllocateAndOverwrite()
    {
        using var buffer = new HeapResizableDirectMemory(ByteCount);
        new Span<byte>((void*)buffer.Pointer, ByteCount).Fill(0x5a);
    }

    [IterationSetup(Target = nameof(MarshalGrow))]
    public void SetUpMarshalGrowth()
    {
        for (var index = 0; index < _buffers.Length; index++)
        {
            _buffers[index] = new MarshalHeap(ResizableDirectMemoryBase.MinimumCapacity);
        }
    }

    [IterationSetup(Target = nameof(NativeGrow))]
    public void SetUpNativeGrowth()
    {
        for (var index = 0; index < _buffers.Length; index++)
        {
            _buffers[index] = new HeapResizableDirectMemory();
        }
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = GrowthBatchSize)]
    [BenchmarkCategory("Grow")]
    public void MarshalGrow() => GrowBuffers();

    [Benchmark(OperationsPerInvoke = GrowthBatchSize)]
    [BenchmarkCategory("Grow")]
    public void NativeGrow() => GrowBuffers();

    [IterationCleanup(Targets = new[] { nameof(MarshalGrow), nameof(NativeGrow) })]
    public void DisposeBuffers()
    {
        foreach (var buffer in _buffers)
        {
            buffer.Dispose();
        }
    }

    private void GrowBuffers()
    {
        foreach (var buffer in _buffers)
        {
            buffer.ReservedCapacity += ByteCount;
        }
    }

    // The default zero-initializing path from main at 5b708fb, using the same
    // resizable base class as the production allocator.
    private sealed class MarshalHeap : ResizableDirectMemoryBase
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MarshalHeap(long minimumReservedCapacity)
        {
            if (minimumReservedCapacity < MinimumCapacity)
            {
                minimumReservedCapacity = MinimumCapacity;
            }
            ReservedCapacity = minimumReservedCapacity;
            UsedCapacity = 0;
        }

        protected override string ObjectName => nameof(MarshalHeap);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void DisposePointer(IntPtr pointer, long usedCapacity) => Marshal.FreeHGlobal(pointer);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
        {
            if (newReservedCapacity == 0)
            {
                Marshal.FreeHGlobal(Pointer);
                Pointer = IntPtr.Zero;
                return;
            }

            var size = new IntPtr(newReservedCapacity);
            var currentPointer = Pointer;
            var pointer = currentPointer == IntPtr.Zero
                ? Marshal.AllocHGlobal(size)
                : Marshal.ReAllocHGlobal(currentPointer, size);
            if (newReservedCapacity > oldReservedCapacity)
            {
                NativeMemory.Clear((byte*)pointer + oldReservedCapacity, (nuint)(newReservedCapacity - oldReservedCapacity));
            }
            Pointer = pointer;
        }
    }
}
