<!-- markdownlint-disable-next-line MD043 -->
# C# changelog

## 0.18.0

- Use `Resize(size)` to change the used byte count and grow the reservation
  when needed. Use `Reserve(additional)` to preallocate and `ShrinkToFit()`
  to release spare capacity. The capacity setters are obsolete and retain
  their previous behavior for existing callers.

## 0.17.2

- Add BenchmarkDotNet workloads comparable to the mem-rs Criterion suite.
  Run the C# benchmarks on demand in CI and download the reports as an artifact.

## 0.17.1

- Add C# model-based tests for memory backends and regression coverage for
  mapped-file reopen and temporary-file cleanup. CI publishes Cobertura reports.
- Add a runnable C# example that writes and verifies a persistent mapped file.

## 0.17.0

- Add `IRawMemory<T>` and `AsRawMemory<T>()` for writable typed spans,
  initialized growth, element-based resizing, and capacity management over
  any writable resizable direct memory block. `GrowZeroed` clears newly used
  bytes even when reusing a reservation after a shrink.

## 0.16.0

- Resizable direct memory reports `CapacityOverflowException`,
  `CapacityBelowUsedException`, and `OverGrowException` for invalid capacity
  requests. They all derive from `ArgumentOutOfRangeException`.
- `AllocationException` derives from `IOException` and carries the original
  allocator or file I/O failure in `InnerException`. Update handlers for
  `OverflowException` and `OutOfMemoryException` that covered reserve or
  allocation operations to catch `CapacityOverflowException` and
  `AllocationException`, respectively.
- Use `TryGrow(additional)` to increase the used byte count when the current
  reservation has enough space.

## 0.15.0

- Add interchangeable .NET and native file-mapping backends. The native
  backend uses `mremap` for reservation growth on Linux when available.
- Open existing files with `FileAccess.Read` and read typed data through
  `AsReadOnlySpan<T>()`.

## 0.14.0

- `FileArrayMemory<T>` uses positional I/O for its indexer and exposes
  `Read(long, Span<T>)` and `Write(long, ReadOnlySpan<T>)`. Disjoint ranges can
  be accessed concurrently, and writes that grow the file are serialized.

## 0.13.0

- Use `NativeMemory` for heap reservations. The default initial allocation
  uses `AllocZeroed`, and growth clears only the newly reserved bytes.
- Add an optional power-of-two byte alignment for
  `HeapResizableDirectMemory` allocations and resizes. A failed native resize
  preserves the previous address, capacities, and contents.

## 0.12.0

- Accept an optional `ILogger` for file-mapped and temporary-file diagnostics
  such as resizing, truncation, flushing, and sparse growth. Logging is off
  by default.

## 0.11.0

- Add whole-view, byte-range, asynchronous, and periodic flushing to
  `FileMappedResizableDirectMemory`. Call `Sync()` to also persist file
  data and metadata.
- Explicit disposal flushes persistent mappings and syncs the final file
  length by default. Set `FlushOnDispose = false` to skip this step.
  Temporary mapped files default to skipping it because disposal deletes them.

## 0.10.0

- Growing a file-mapped reservation leaves the new region sparse on file
  systems that support sparse files, including NTFS.

## 0.9.1

- Support .NET 10 and .NET 11 using the framework memory-mapping APIs.
- Enable the SDK's latest recommended .NET analyzers for the library.

## 0.9.0

- Add a heap constructor option to skip zero-initialization on allocation and
  reservation growth. Existing constructors keep clearing new bytes.

## 0.8.0

- Add a configurable byte growth step to heap, file-mapped, and temporary-file
  memory. Use `Reserve(additional)` to make room beyond the used byte count
  before adding data.

## 0.7.1

- A failed `ReservedCapacity` change no longer leaves
  `FileMappedResizableDirectMemory` unmapped. The memory keeps its previous
  capacity, file length, and mapping, so `Pointer` stays usable. After a failed
  truncation on Windows, read `Pointer` again because the restored view can
  have a different address.
- `PointerChanged` also runs when a failed `ReservedCapacity` change leaves the
  block at another address, before the exception propagates. If that handler
  throws, an `AggregateException` contains both exceptions.

## 0.7.0

- `IResizableDirectMemory` exposes `PointerChanged` and `CapacityChanged`
  events. Custom implementations must declare both events. Implementations
  that derive from `ResizableDirectMemoryBase` inherit them.

## 0.6.1

- Shrinking a `HeapResizableDirectMemory` reservation to or above
  `UsedCapacity` preserves the retained bytes. Growing the reservation clears
  only the newly reserved bytes.

## 0.6.0

- Target .NET 11 and use the framework memory-mapping and SDK Source Link support.
- Package the NuGet icon with the assembly.

## 0.5.2

- Document how `FileMappedResizableDirectMemory` reserves whole system pages
  when it opens a file. Regression tests cover page boundaries, custom minimum
  reservations, and overflow.

## 0.5.1

- Document when the `ReservedCapacity` and `UsedCapacity` setters throw
  `ArgumentOutOfRangeException`.
- Clarify initial heap and mapped-file reservations, backing storage disposal,
  and index bounds for writes to direct memory through the array adapter.

## 0.5.0

- `IArrayMemory<T>.Length` reports the number of complete elements for
  `ArrayMemory<T>`, `FileArrayMemory<T>`, and
  `DirectMemoryAsArrayMemoryAdapter<T>`. Custom `IArrayMemory<T>` implementations
  must implement `Length`.
- `IMemory.Size` reports bytes for all three implementations.
  `ArrayMemory<T>.Size` now reports the byte size of the element storage.
  Use `Length` in index bounds and loops. The `ArrayMemory<T>` constructor
  takes an element count.
- Indexed reads outside `0 <= index < Length` throw
  `ArgumentOutOfRangeException`. Check `Length` before reading if your code
  previously relied on the zero or default value returned by `FileArrayMemory<T>`
  past the end of the file.
