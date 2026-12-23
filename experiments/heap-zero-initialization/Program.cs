using System;
using System.Diagnostics;
using Platform.Memory;

const int samples = 31;
Console.WriteLine("New bytes   Scenario                     Zero (us)    Skip (us)   Speedup");
foreach (var byteCount in new[] { 64 * 1024, 16 * 1024 * 1024 })
{
    foreach (var grow in new[] { false, true })
    {
        foreach (var overwrite in new[] { false, true })
        {
            var zero = new double[samples];
            var skip = new double[samples];
            // Warm up both paths and alternate the order of the measured runs.
            for (var sample = -4; sample < samples; sample++)
            {
                var zeroFirst = sample % 2 == 0;
                var first = Measure(byteCount, grow, overwrite, zeroInitialize: zeroFirst);
                var second = Measure(byteCount, grow, overwrite, zeroInitialize: !zeroFirst);
                if (sample >= 0)
                {
                    zero[sample] = zeroFirst ? first : second;
                    skip[sample] = zeroFirst ? second : first;
                }
            }
            Array.Sort(zero);
            Array.Sort(skip);
            var scenario = (grow ? "grow" : "allocate") + (overwrite ? " + overwrite" : "");
            var zeroMedian = zero[samples / 2];
            var skipMedian = skip[samples / 2];
            Console.WriteLine($"{byteCount,9}   {scenario,-24} {zeroMedian,12:F3} {skipMedian,12:F3} {zeroMedian / skipMedian,8:F2}x");
        }
    }
}

static unsafe double Measure(int byteCount, bool grow, bool overwrite, bool zeroInitialize)
{
    using var existing = grow ? new HeapResizableDirectMemory(1, zeroInitialize) : null;
    var oldCapacity = (int)(existing?.ReservedCapacity ?? 0);
    if (existing != null)
    {
        new Span<byte>((void*)existing.Pointer, oldCapacity).Fill(0x5a);
        existing.UsedCapacity = oldCapacity;
    }

    var start = Stopwatch.GetTimestamp();
    using var fresh = grow ? null : new HeapResizableDirectMemory(byteCount, zeroInitialize);
    var memory = existing ?? fresh!;
    if (grow)
    {
        memory.ReservedCapacity = oldCapacity + byteCount;
    }
    if (overwrite)
    {
        new Span<byte>((byte*)memory.Pointer + oldCapacity, byteCount).Fill(0x42);
    }
    return Stopwatch.GetElapsedTime(start).TotalMicroseconds;
}
