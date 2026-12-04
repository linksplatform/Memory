# C# memory benchmarks

Run from the repository root with the SDK pinned by `global.json` and the
.NET 10 runtime. BenchmarkDotNet writes CSV, GitHub Markdown, full JSON, and
logs under `BenchmarkDotNet.Artifacts`.

```sh
dotnet restore csharp/Platform.Memory.Benchmarks --locked-mode
dotnet run -c Release --no-restore --project csharp/Platform.Memory.Benchmarks
```

Add `-- --list flat` to list benchmark methods, or use a filter for a
specific workload. The Dry job runs every selected case once for validation.

```sh
dotnet run -c Release --no-restore --project csharp/Platform.Memory.Benchmarks -- \
  --filter '*MemoryAccessBenchmarks*' --job Dry
```

Once the workflow is on the default branch, open GitHub's Actions tab, select **C# benchmarks** and choose **Run workflow**
to collect measurements on Ubuntu. Download `csharp-benchmark-results` from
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

| Criterion group | BenchmarkDotNet case | Elements |
| --- | --- | --- |
| `sync_global_grow` | `HeapGrowthBenchmarks.ResizableHeap` | 100, 1,000, 10,000, 100,000 |
| `sync_file_mapped_grow` | `FileGrowthBenchmarks.Mapped` | 100, 1,000, 10,000, 100,000 |
| `sync_random_read` | `MemoryAccessBenchmarks.HeapRandomRead` | 1,000, 10,000, 100,000 |
| `sync_sequential_write` | `MemoryAccessBenchmarks.HeapSequentialWrite` | 1,000, 10,000, 100,000 |
| `sync_grow_shrink_cycle` | `GrowShrinkBenchmarks.ResizableHeap` | 100, 1,000, 10,000 |
| `async_file_mem_grow` | `FileGrowthBenchmarks.AsyncMapped` | 100, 1,000, 10,000, 100,000 |
| `async_random_read` | `MemoryAccessBenchmarks.AsyncMappedRandomRead` | 1,000, 10,000, 100,000 |
| `compare_sync_async` | `PersistenceBenchmarks.Mapped` and `AsyncMapped` | 1,000, 10,000 |

To run the corresponding Criterion cases, run
`cargo bench --bench memory_benchmarks --features async` from the `rust`
submodule. [Pinned Criterion workloads][criterion].

C# async cases dispatch mapped operations through the .NET thread pool
with `Task.Run`. Rust's `AsyncFileMem` uses a dedicated I/O thread per
instance. The C# comparison dispatches one task per indexed write, matching
the operation granularity of Rust. Mapped growth and persistence include
temporary file creation and cleanup, and a flush and file sync on
disposal. The package heap and mapped backends initially reserve at least
one page. BenchmarkDotNet's memory diagnostics report managed allocations.

## Additional C# comparisons

- `HeapGrowthBenchmarks` compares `HeapResizableDirectMemory`, a managed
  array, direct `NativeMemory.AllocZeroed`, and `Marshal.AllocHGlobal` with
  explicit clearing. All four then fill the requested elements with 42.
- `FileGrowthBenchmarks` compares growing, zeroing, and syncing a mapping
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

[criterion]: https://github.com/linksplatform/mem-rs/blob/66fde555cecb9baa8a2c24f85f62c7f00ca85078/benches/memory_benchmarks.rs
