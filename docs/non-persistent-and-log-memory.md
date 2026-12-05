<!-- markdownlint-disable-next-line MD043 -->
# Non-persistent and append-only memory

[Issue #130](https://github.com/linksplatform/Memory/issues/130) explores
memory that has no persistent backing file, writes whose contents can be
discarded, and writes that can be replayed in order.

## Non-persistent memory

- For scratch buffers, rebuildable indexes, and intermediate results, use
  C# or C++ `HeapResizableDirectMemory`, or Rust `Global<T>`.
- For page-granular buffers without an application-owned backing file, Rust
  provides `VirtualMem<T>`. [Issue #11][virtual-memory] tracks a related C#
  backend.
- For working sets that can use a temporary backing file, C# and C++ provide
  `TemporaryFileMappedResizableDirectMemory` and Rust provides `TempFile<T>`.
- To benchmark a serializer without file I/O or disable an optional output
  stream, use a write sink such as .NET [`Stream.Null`][stream-null] or Rust
  [`std::io::sink()`][rust-sink].

Heap blocks preserve the retained bytes across resizing and free their
allocation when released. Anonymous mappings also retain writes while mapped.
The operating system can page out heap or anonymous memory. A temporary
mapping uses a real file while open, and an abrupt termination can bypass
application cleanup. Ordinary heap allocation and anonymous mapping alone
are insufficient if bytes must stay off disk. [C# heap][csharp-heap],
[C++ heap][cpp-heap], [POSIX `mmap`][mmap], [Linux swap][swap],
[C# temporary mapping][csharp-temp], [C++ temporary mapping][cpp-temp],
[Rust backends][rust-backends].

**Decision.** Use the existing heap types for ordinary non-persistent
storage and keep anonymous page allocation under [issue #11][virtual-memory].
An anonymous backend would need resize behavior that preserves live bytes and
reports a moved pointer across supported platforms. For discarded output, use
a write sink. A writable `IResizableDirectMemory` pointer lets callers write
and read bytes directly. Those writes bypass the memory implementation.
[C# direct-memory contract][csharp-direct],
[C++ direct-memory contract][cpp-direct].

## Append-only log memory

A log stores ordered records. For example, a write-ahead journal can record
updates before applying them to durable state, and an event log can replay
accepted events to rebuild an index. A read-only view over committed
records can support sequential readers. A durable log needs a way to find
record boundaries, detect an incomplete tail, define when an append is
committed and synced, and order writes when callers append concurrently.
A recovery test would reopen a log with a partial final write and verify
that replay returns only committed records. [SQLite write-ahead log
format][sqlite-wal].

A caller can overwrite earlier bytes through a writable direct pointer.
The resize operation can also shorten the used range. `IMemory` only
reports size and offers no append or replay operation. A file array lets
callers write at an index, including one that already holds data. C# mapped-file
diagnostics report lifecycle events such as map, resize, and flush. Writes
through the pointer bypass those events. [C# resize contract][csharp-resize],
[C++ resize contract][cpp-resize], [C# size contract][csharp-memory],
[C++ size contract][cpp-memory], [C# file arrays][csharp-file-array],
[C++ file arrays][cpp-file-array],
[C# mapping diagnostics][mapping-diagnostics].

**Decision.** Keep an append-only log out of the memory backends. If a
consumer needs a shared journal or replay facility, define a dedicated
append and sequential-read API above a file or stream. The consumer's
record format, required durability, and writer model determine the recovery
protocol. An on-disk implementation could reuse existing file I/O with
exclusive control of the writable handle.

[csharp-heap]: ../csharp/Platform.Memory/HeapResizableDirectMemory.cs
[cpp-heap]: ../cpp/Platform.Memory/HeapResizableDirectMemory.h
[csharp-temp]: ../csharp/Platform.Memory/TemporaryFileMappedResizableDirectMemory.cs
[cpp-temp]: ../cpp/Platform.Memory/TemporaryFileMappedResizableDirectMemory.h
[csharp-direct]: ../csharp/Platform.Memory/IDirectMemory.cs
[cpp-direct]: ../cpp/Platform.Memory/IDirectMemory.h
[csharp-resize]: ../csharp/Platform.Memory/IResizableDirectMemory.cs
[cpp-resize]: ../cpp/Platform.Memory/IResizableDirectMemory.h
[csharp-memory]: ../csharp/Platform.Memory/IMemory.cs
[cpp-memory]: ../cpp/Platform.Memory/IMemory.h
[csharp-file-array]: ../csharp/README.md#array-memory
[cpp-file-array]: ../cpp/README.md#file-arrays
[mapping-diagnostics]: ../csharp/Platform.Memory/FileMappedMemoryLog.cs
[virtual-memory]: https://github.com/linksplatform/Memory/issues/11
[rust-backends]:
    https://github.com/linksplatform/mem-rs/blob/66fde555cecb9baa8a2c24f85f62c7f00ca85078/README.md#backends
[mmap]: https://pubs.opengroup.org/onlinepubs/9799919799/functions/mmap.html
[swap]: https://docs.kernel.org/mm/page_tables.html
[stream-null]: https://learn.microsoft.com/dotnet/api/system.io.stream.null
[rust-sink]: https://doc.rust-lang.org/std/io/fn.sink.html
[sqlite-wal]: https://www.sqlite.org/fileformat2.html#the_write_ahead_log
