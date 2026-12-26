<!-- markdownlint-disable-next-line MD043 -->
# C# memory benchmarks

Run from the repository root with the SDK pinned by `global.json` and the
.NET 10 runtime. BenchmarkDotNet 0.15.8 [cannot validate .NET 11](https://github.com/dotnet/BenchmarkDotNet/issues/3354#issuecomment-7995829222)
for its isolated processes. BenchmarkDotNet writes CSV, GitHub Markdown, full JSON, and
logs under `BenchmarkDotNet.Artifacts`.

```sh
dotnet restore csharp/Platform.Memory.Benchmarks --locked-mode
dotnet run -c Release --no-restore \
  --project csharp/Platform.Memory.Benchmarks -- --filter '*' \
  --job Default --warmupCount 3 --iterationCount 15 --iterationTime 100
```

Add `-- --list flat` to list benchmark methods, or use a filter for a
specific workload. The Dry job runs every selected case once for validation.

```sh
dotnet run -c Release --no-restore \
  --project csharp/Platform.Memory.Benchmarks -- \
  --filter '*MemoryAccessBenchmarks*' --job Dry
```

In GitHub's Actions tab, open **C# benchmarks**, choose **Run workflow**,
and select a branch to measure on Ubuntu. The manual run uses the warmup and
iteration settings shown above. Download `csharp-benchmark-results` from
the completed run. The same workflow runs the Dry job on relevant pull
requests and uploads its reports.

## Comparison with mem-rs

The C# `ulong` and Rust `u64` workloads use the same element counts. Use
time per operation on the same machine and filesystem when comparing the
two tools. One operation is one method invocation. In particular, both
random-read workloads read **one element** per invocation. Criterion labels
the Rust random-read cases as 1,000 elements per invocation, so use its time
estimate for those comparisons. Sequential write visits the entire range.
For file-backed cases, the operating system may cache data between calls.

The corresponding BenchmarkDotNet cases are grouped by element counts.

- 100, 1,000, 10,000, and 100,000 elements
  - `sync_global_grow` → `HeapGrowthBenchmarks.ResizableHeap`
  - `sync_file_mapped_grow` → `FileGrowthBenchmarks.Mapped`
  - `async_file_mem_grow` → `FileGrowthBenchmarks.AsyncMapped`
- 1,000, 10,000, and 100,000 elements
  - `sync_random_read` → `MemoryAccessBenchmarks.HeapRandomRead`
  - `sync_sequential_write` → `MemoryAccessBenchmarks.HeapSequentialWrite`
  - `async_random_read` → `MemoryAccessBenchmarks.AsyncMappedRandomRead`
- 100, 1,000, and 10,000 elements
  - `sync_grow_shrink_cycle` → `GrowShrinkBenchmarks.ResizableHeap`
- 1,000 and 10,000 elements
  - `compare_sync_async` → `PersistenceBenchmarks.Mapped` and `AsyncMapped`

To run the corresponding Criterion cases, run
`cargo bench --bench memory_benchmarks --features async` from the `rust`
submodule. [Pinned Criterion workloads][criterion].

C# async cases use `AsyncMemory<T>` with a channel and a dedicated I/O thread
per instance, like Rust's `AsyncFileMem`. Allocation, mapping, access, and
disposal run on that thread. The C# comparison dispatches one request per
indexed write, matching the operation granularity of Rust. Mapped growth and
persistence include temporary file creation and cleanup, and a flush and file
sync on disposal. The package heap and mapped backends initially reserve at least
one page. BenchmarkDotNet's memory diagnostics report managed allocations.

## Additional C# comparisons

- `AsyncMemoryBenchmarks` compares synchronous and dedicated-thread reads,
  writes, resize cycles, and view flushes on already-open mappings at one
  and 1,000 elements. Both read cases return a copied array and both write
  cases copy a prebuilt buffer. Resize shrinks to zero then fills the original
  length within the retained reservation. `FileGrowthBenchmarks` measures
  allocation, mapping, initialized growth, and disposal as a separate workload;
  both mapped cases fill with 42. Run just the new comparisons with
  `--filter '*AsyncMemoryBenchmarks*'`. Compare method pairs at the same
  element count; the dispatch cost can dominate small operations.
- `HeapGrowthBenchmarks` compares `HeapResizableDirectMemory`, a managed
  array, direct `NativeMemory.AllocZeroed`, and `Marshal.AllocHGlobal` with
  explicit clearing. All four then fill the requested elements with 42.
- `FileGrowthBenchmarks` compares growing, filling, and syncing a mapping
  with extending and syncing a `FileArrayMemory<ulong>`.
  `SparseGrowthBenchmarks` extends a 16 or 64 MiB logical file and writes only
  the final element. Allocation of the intervening range depends on the
  filesystem and backend.
- `MemoryAccessBenchmarks` compares pseudo-random reads and writes and
  sequential writes on the heap, mapping, and file array. The sequential
  file-array cases show both one indexed write per element and a bulk span
  write from a prebuilt buffer. Access cases time an already-open backend.
- `ReopenBenchmarks` opens the same persisted file through each file backend,
  reads the last element, and closes it. Fixture creation and its sync run
  during setup.

[criterion]: https://github.com/linksplatform/mem-rs/blob/0a5b7b2c3eb71453a6ae39401b7b77be44507c85/benches/memory_benchmarks.rs
