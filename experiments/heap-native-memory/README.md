<!-- markdownlint-disable-next-line MD043 -->
# Heap allocator benchmark

BenchmarkDotNet compares the default `HeapResizableDirectMemory` with the
previous zero-initializing implementation from
[`5b708fb`](https://github.com/linksplatform/Memory/blob/5b708fb/csharp/Platform.Memory/HeapResizableDirectMemory.cs).
The baseline uses `Marshal.AllocHGlobal` and `ReAllocHGlobal` with
`NativeMemory.Clear`. Both implementations use the same resizable base class.

Run from the root of the repository with the SDK pinned by `global.json` and
the .NET 10 runtime installed.

```sh
dotnet run -c Release --project experiments/heap-native-memory -- \
  --filter '*' --job short --iterationCount 8 --warmupCount 3 --iterationTime 150
```

- `Allocate` measures construction and disposal for a 4 KiB or 4 MiB request.
- `AllocateAndOverwrite` also writes the requested bytes before disposal to
  include first-touch cost when the allocator uses demand-zero pages.
- `Grow` adds 4 KiB or 4 MiB to a page-sized block. Each timed invocation grows
  16 blocks. Setup and cleanup run outside the timed interval, and the reported
  time is per block.
