<!-- markdownlint-disable-next-line MD043 -->
# Non-persistent and append-only memory

[Issue #130](https://github.com/linksplatform/Memory/issues/130) explores
memory that has no persistent backing file, writes whose contents can be
discarded, and writes that can be replayed in order.

## Non-persistent memory

- For scratch buffers, rebuildable indexes, and intermediate results, use
  C# or C++ `HeapResizableDirectMemory`, or Rust `Global<T>`.
- For page-granular buffers without an application-owned backing file, use
  [C#][cs-pages] or [C++][cpp-pages] `VirtualResizableDirectMemory` and
  `VirtualArrayMemory<T>`, or Rust `VirtualMem<T>`.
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
storage and the existing anonymous mappings for page-based growth. For discarded output, use
a write sink. A writable `IResizableDirectMemory` pointer lets callers write
and read bytes directly. Those writes bypass the memory implementation.
[C# direct-memory contract][csharp-direct],
[C++ direct-memory contract][cpp-direct].

## Function-backed memory

**Decision.** Implement `FunctionArrayMemory<T>` in
[C#](../csharp/Platform.Memory/FunctionArrayMemory.cs) and
[C++](../cpp/Platform.Memory/FunctionArrayMemory.h). An indexed view can
compute a value on every read, including repeated reads of the same index.
This works for procedural images, sequences and simulated device registers.
It needs no allocation proportional to the length. A direct pointer would
bypass the callbacks.

An infinite function can supply any number of finite windows. Capture the
window origin in the reader and add the local index to it. This keeps
`IArrayMemory` compatible with callers that need a finite element count and
byte size. The constructor rejects lengths whose byte size exceeds C#
`long` or C++ `std::size_t`. Both reads and writes check bounds before calling
user code. In C++ use `Get` or convert a mutable subscript to the element
type to read immediately. A mutable subscript itself is a proxy.

Omit the writer for read-only access. In that case `CanWrite` is false and
an in-range write throws `NotSupportedException` or `std::logic_error`.
A writer can discard a value, reject it by throwing, forward it to a device,
or update a sparse table that the reader consults first. Callback errors
propagate. Callers manage synchronization and the lifetime of captured
resources, including objects captured by reference in C++.

### Run the examples

From the repository root, run the [C# example](../examples/function-memory/Program.cs)
to read a square beyond a 64-bit index, then replay two edits to a trillion-element
view. Clearing the sparse table restores the original value `999999999999`.
Replay restores `42`. The [C++ example](../examples/function-memory/main.cpp)
prints a generated pixel (`255`), its override (`128`) and a zero after a
discarded write.

```sh
dotnet run --project examples/function-memory
c++ -std=c++23 -Icpp/Platform.Memory examples/function-memory/main.cpp -o /tmp/function-memory
/tmp/function-memory
```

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

The C# example appends each write to an in-memory list before updating
the sparse table. Replay applies records directly to the table so it cannot
append duplicates. The list is volatile and assumes a single writer.

**Decision.** Keep an append-only log out of the direct-memory backends. If a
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
[cs-pages]: ../csharp/README.md#anonymous-virtual-memory
[cpp-pages]: ../cpp/README.md#anonymous-virtual-memory
[rust-backends]:
    https://github.com/linksplatform/mem-rs/blob/0a5b7b2c3eb71453a6ae39401b7b77be44507c85/README.md#backends
[mmap]: https://pubs.opengroup.org/onlinepubs/9799919799/functions/mmap.html
[swap]: https://docs.kernel.org/mm/page_tables.html
[stream-null]: https://learn.microsoft.com/dotnet/api/system.io.stream.null
[rust-sink]: https://doc.rust-lang.org/std/io/fn.sink.html
[sqlite-wal]: https://www.sqlite.org/fileformat2.html#the_write_ahead_log
