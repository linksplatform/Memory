// Finite probes of Platform.Memory 0.4.1 behaviour, compared with platform-mem (mem-rs) 0.6.2.
// Each probe prints EXPECTED (mem-rs-like) and ACTUAL behaviour. Nothing allocates more than a few pages.
using System;
using System.IO;
using Platform.Memory;

static void Probe(string name, Action body)
{
    Console.WriteLine($"## {name}");
    try { body(); }
    catch (Exception e) { Console.WriteLine($"   ACTUAL: {e.GetType().Name}: {e.Message.Split('\n')[0]}"); }
}

var page = ResizableDirectMemoryBase.MinimumCapacity;
Console.WriteLine($"page size = {page}, OS = {Environment.OSVersion}, runtime = {Environment.Version}");

Probe("P1 (#93) HeapResizableDirectMemory: shrink ReservedCapacity of an empty memory", () =>
{
    Console.WriteLine("   EXPECTED: ReservedCapacity becomes 1024 (mem-rs: set_capacity below capacity only releases room)");
    using var m = new HeapResizableDirectMemory();
    m.ReservedCapacity = 1024;
    Console.WriteLine($"   ACTUAL: ReservedCapacity = {m.ReservedCapacity}");
});

Probe("P2 FileMappedResizableDirectMemory: reopening a file whose size is an exact multiple of the reservation step", () =>
{
    Console.WriteLine($"   EXPECTED: ReservedCapacity = {2 * page} (mem-rs capacity::round_up does not add a page for exact multiples)");
    var path = Path.GetTempFileName();
    File.WriteAllBytes(path, new byte[2 * page]);
    using (var m = new FileMappedResizableDirectMemory(path))
    {
        Console.WriteLine($"   ACTUAL: UsedCapacity = {m.UsedCapacity}, ReservedCapacity = {m.ReservedCapacity}");
    }
    File.Delete(path);
});

Probe("P3 FileMappedResizableDirectMemory: failed resize leaves the memory without a mapping", () =>
{
    Console.WriteLine("   EXPECTED: the resize throws, and Pointer/ReservedCapacity keep the previous valid mapping (mem-rs#38 behaviour)");
    var path = Path.GetTempFileName();
    var m = new FileMappedResizableDirectMemory(path);
    var before = m.Pointer;
    try { m.ReservedCapacity = long.MaxValue / 2; }
    catch (Exception e) { Console.WriteLine($"   resize threw {e.GetType().Name}: {e.Message.Split('\n')[0]}"); }
    Console.WriteLine($"   ACTUAL: Pointer before = 0x{before:x}, after = 0x{m.Pointer:x}, ReservedCapacity = {m.ReservedCapacity}, file length = {new FileInfo(path).Length}");
    m.Dispose();
    File.Delete(path);
});

Probe("P4 FileArrayMemory<long>.Size and DirectMemoryAsArrayMemoryAdapter<long>.Size units", () =>
{
    Console.WriteLine("   EXPECTED: one unit for every IArrayMemory<T> (mem-rs: len() is always an element count)");
    var path = Path.GetTempFileName();
    using (var f = new FileArrayMemory<long>(path)) { f[2] = 7; Console.WriteLine($"   ACTUAL: FileArrayMemory<long> after f[2] = 7: Size = {f.Size} (bytes), f[2] = {f[2]}, f[100] = {f[100]} (read past end returns default)"); }
    File.Delete(path);
    var a = new ArrayMemory<long>(3);
    Console.WriteLine($"   ACTUAL: ArrayMemory<long>(3).Size = {a.Size} (elements)");
    using var heap = new HeapResizableDirectMemory();
    heap.UsedCapacity = 3 * sizeof(long);
    using var adapter = new DirectMemoryAsArrayMemoryAdapter<long>(heap);
    Console.WriteLine($"   ACTUAL: DirectMemoryAsArrayMemoryAdapter<long> over 3 longs: Size = {adapter.Size} (bytes)");
});

Probe("P5 Negative capacities: docs say 'If less than zero the value is replaced with zero'", () =>
{
    using var m = new HeapResizableDirectMemory();
    m.UsedCapacity = -1;
    Console.WriteLine($"   ACTUAL: UsedCapacity = {m.UsedCapacity}");
});

Probe("P6 Shrinking UsedCapacity and growing it again does not re-zero the cut bytes", () =>
{
    Console.WriteLine("   EXPECTED (mem-rs grow_zeroed): bytes cut by a shrink read as zeros after regrowth");
    unsafe
    {
        using var m = new HeapResizableDirectMemory();
        m.UsedCapacity = 8;
        ((byte*)m.Pointer)[7] = 42;
        m.UsedCapacity = 0;
        m.UsedCapacity = 8;
        Console.WriteLine($"   ACTUAL: byte[7] after shrink+regrow = {((byte*)m.Pointer)[7]} (UsedCapacity is only a counter; there is no initializing grow API)");
    }
});

Probe("P7 Disposed TemporaryFileMappedResizableDirectMemory removes its file; FileMapped truncates the file to UsedCapacity", () =>
{
    var path = Path.GetTempFileName();
    using (var m = new FileMappedResizableDirectMemory(path)) { m.UsedCapacity = 10; Console.WriteLine($"   while open: file length = {new FileInfo(path).Length}"); }
    Console.WriteLine($"   ACTUAL: after Dispose file length = {new FileInfo(path).Length} (mem-rs keeps a whole number of pages and tracks length externally)");
    File.Delete(path);
});
