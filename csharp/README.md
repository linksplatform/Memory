<!-- markdownlint-disable-next-line MD043 -->
# C# memory

Install [Platform.Memory](https://www.nuget.org/packages/Platform.Memory)
with `dotnet add package Platform.Memory` in a .NET 10 or .NET 11 project.
Import `Platform.Memory`. See the [API reference](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.html)
for signatures and the [documentation home](https://linksplatform.github.io/Memory/)
for other languages. Check the package version against the changelog when
using examples from the development branch.

```csharp
using Platform.Memory;

using var storage = new HeapResizableDirectMemory();
var numbers = storage.AsRawMemory<int>();
numbers.GrowFilled(3, 7);
numbers.AsSpan()[1] = 42; // 7, 42, 7
```

Choose [heap storage](#heap-memory-initialization) for a growable buffer,
[fixed allocations](#fixed-allocations) for a stable capacity or
[mapped files](#mapped-files) for persistence. Use [shared memory](#shared-memory)
for concurrent callbacks or [asynchronous memory](#asynchronous-memory)
to move operations to an I/O thread.

## Anonymous virtual memory

`VirtualResizableDirectMemory` reserves address space on Windows, Linux and
macOS. `Size` counts used bytes and `ReservedCapacity` counts accessible
whole pages. Fresh pages are zeroed. Initialize reused bytes explicitly or
use [typed growth](#typed-resizable-memory). Pass a positive second argument
to bound the address range and prevent relocation until the mapping is
released. With automatic sizing, growth can move the pointer.
`ShrinkToFit()` releases spare whole pages and releases the mapping at size
zero. Supply an `IVirtualMemoryMapper` to customize page management.

`VirtualArrayMemory<T>` has fixed capacity in unmanaged elements. One
argument sets both capacity and length. To start empty, pass zero as the
initial length. `Resize` fills new elements and `AsSpan()` exposes the
current range. Finish using the span before resizing or disposing.

```csharp
using var array = new VirtualArrayMemory<int>(1024, 0);
array.Resize(3, 7);
array[1] = 42;
```

## Direct access to array memory

For indexed access to an `IDirectMemory` block, construct
`DirectMemoryAsArrayMemoryAdapter<T>` with a whole number of elements.
`Length` follows the current byte size divided by the element size.
Reads check bounds. For writes, check `0 <= index && index < Length`
yourself and use writable storage. Disposing this adapter also disposes
the underlying block when it implements `IDisposable`.

Use a live pin for an `ArrayMemory<T>` of unmanaged elements. Both access
paths see the same writes. Keep the adapter alive for every use of its
address and release the pin promptly.

```csharp
var source = new ArrayMemory<int>(2);
using var view = new ArrayMemoryAsDirectMemoryAdapter<int>(source);
System.Runtime.InteropServices.Marshal.WriteInt32(view.Pointer, 42);
// source[0] is now 42.
```

For any `IArrayMemory<T>`, including file-backed storage, use
`ArrayMemoryAsDirectMemoryAdapterGeneral<T>`. It copies `Length` complete
elements into one managed array. Repeated pointer reads keep pending edits.
`SyncToArrayMemory()` and `Dispose()` each write the entire snapshot back.
Pass `isReadOnly: true` to skip both writes. A read-only direct source also
makes the snapshot read-only. Respect `IsReadOnly` when using raw pointers.

Keep the source open and exclusively borrowed until disposal. A changed
element count rejects write-back. An I/O error can leave a partial update.
Neither adapter owns the source. Both expose a zero address for empty views
and report byte sizes. Never race access with disposal or use a saved
address afterwards.

## Asynchronous memory

`AsyncMemory<T>` runs allocation, mapping, typed access, resizing, flushing,
and disposal on one dedicated I/O thread. Calls enqueue requests through
`System.Threading.Channels` and return `ValueTask` results. A page fault or
large resize occupies the I/O thread while the caller can await its result.

```csharp
// Use a new file for this example.
await using var memory = await AsyncMemory<int>.CreateAsync(
    () => new FileMappedResizableDirectMemory(path));
await memory.GrowAsync(3, 42);
await memory.WriteAsync(1, new[] { 7, 9 });
int[] values = await memory.ReadAsync(0, 3); // 42, 7, 9
await memory.ResizeAsync(5); // New elements are initialized to default(int).
await memory.FlushAsync();
```

Pass a factory that creates a heap, persistent mapping, or temporary mapping.
The factory runs on the I/O thread and transfers exclusive ownership of the
storage. Keep all access through the wrapper. A custom `IRawMemory<T>` can
instead use the overload with an explicit disposal callback and an optional
flush callback; both callbacks run on the I/O thread.

Use `WithAsync` for a compound operation on the typed backend. The callback
runs synchronously on the worker. Return an independent result, keep all
views within the callback, and never wait on the same worker or dispose
the backend from inside the callback.

Use `GrowZeroedAsync` to append zeroed elements and `ShrinkAsync` to remove
a count from the end. `SyncAsync` queues a view flush and file sync on
built-in mappings. A custom typed backend controls durability through its
flush callback. Without one, synchronization on that backend is a no-op.

Indices, lengths, growth, and reservation counts are in elements.
`GetLengthAsync()` reads the initialized length. `ReadAsync` returns an
independent array. `WriteAsync` overwrites an initialized range; keep its
source buffer alive and unchanged until completion. Grow or resize before
writing beyond the current length. `GrowAsync` and `ResizeAsync` initialize
new elements with the optional fill value. `ReserveAsync` retains room
beyond the length, and `ShrinkToFitAsync` releases spare capacity.

Requests execute in channel order. Await dependent operations to establish
their order across callers. The queue is unbounded, so await or limit
outstanding requests when producing sustained traffic. Operation failures
propagate to their callers; the worker continues processing later requests.
`DisposeAsync` rejects new requests with `ObjectDisposedException`, drains
accepted requests, and releases storage exactly once. Concurrent or repeated
disposals share the cleanup result, including any exception. Always use
`await using` or await disposal to release the thread and native resources.

`FlushAsync` invokes the mapped view's synchronous `Flush` on the I/O thread;
heap storage treats flushing as a no-op. It has the view-flush durability
semantics described below. Disposal follows the backing mapping's
`FlushOnDispose` setting and truncates it to the used size. Creation errors,
including a file containing an incomplete element, propagate asynchronously
after any returned backing storage has been released.

See the [benchmark guide](https://github.com/linksplatform/Memory/blob/main/csharp/Platform.Memory.Benchmarks/README.md)
for synchronous versus dedicated-thread comparisons.

## Mapped files

Use `TemporaryFileMappedResizableDirectMemory` for scratch space. It creates
its own file and deletes it on disposal. To reopen data later, supply a
path to the persistent type below.

`FileMappedResizableDirectMemory` stores the native-endian bytes of the values
without a header. See the [shared format](https://github.com/linksplatform/Memory/blob/main/README.md#mapped-file-format).

On writable open, `Size` is the existing length in bytes. The initial
reservation is the smallest whole number of system pages that fits the
existing file and the requested minimum, with at least one page reserved.
Use `Resize` to record the number of initialized bytes before calling
`Dispose` or leaving the `using` block. The file is truncated to that length.

Newly reserved space reads as zero. On file systems that support sparse files,
such as NTFS, the file can grow without allocating disk space for untouched
regions.

If changing the reservation throws, for example because the file system
cannot hold the requested length, the capacity, the file length, and the
mapping remain usable. On Windows, read `Pointer` again after a failed
resize, because the restored view can have a different address.
`PointerChanged` reports that address before the exception propagates.

Use the [typed view](#typed-resizable-memory) to work with elements in a writable
mapping. An empty file represents zero elements. The interop fixture uses the
same byte layout. [Mapped-file fixture](https://github.com/linksplatform/Memory/tree/main/examples/mapped-file-interop#readme)

The runnable [C# persistence example](https://github.com/linksplatform/Memory/tree/main/examples/mapped-file-persistence#readme)
writes values, closes the file, and verifies the data after reopening it.

## Read-only mappings

`FileAccess.Read` opens an existing file for reading. Both capacities equal
the exact file length, including zero for an empty file. Opening and disposing
the mapping leave the file bytes and length intact. Changing the size or
growing the reservation throws `NotSupportedException`.

```csharp
using var memory = new FileMappedResizableDirectMemory(path, FileAccess.Read);
ReadOnlySpan<int> values = memory.AsReadOnlySpan<int>();
```

Spans cover whole unmanaged elements in the used bytes in native byte order.
Use `AsReadOnlySpan<T>(byteOffset, length)` to read a range, including from
a file with more elements than one span can hold. Keep the mapping alive
while using a span. Resizing, disposing, or truncating the backing file in
another process can invalidate the span. Coordinate changes to the file while
readers hold it open.

## Mapping backends

The default `MemoryMappedFileMapper` uses the .NET mapping APIs. Pass
`new NativeMapper()` to select native file mappings on Windows, Linux, or
macOS. Linux first attempts to grow the existing native view with `mremap`.
The address may change, and `PointerChanged` reports any move. Supply an
`IMapper` implementation to use a custom backend.

```csharp
using var memory = new FileMappedResizableDirectMemory(
    path, new NativeMapper(), FileAccess.ReadWrite);
```

## Demand-paged memory

Use `DynamicMemory` for automatic growth and reclamation within a fixed
address range. Omit the path for RAM. With a new file, this example grows
it to 8,193 bytes and then shrinks it to zero.

```csharp
using var store = new DynamicMemory(16 * 1024 * 1024, "store.bin");
store.Access(8192, 1, bytes =>
{
    ref byte value = ref bytes[0];
    value = 42;
});
store.Access(8192, 1, bytes => bytes.Clear());
```

Keep pointers and references inside the synchronous callback. Use one
access at a time and give the instance exclusive use of its file. RAM
access scans the affected pages and releases those that are entirely zero.
File access saves the range on normal return and trims a cleared tail.
Clearing a value after a large gap can require reading back through the gap.

`DemandPagedMemory` owns a volatile byte region of fixed `Capacity`.
Request an in-bounds range with `Access` to read or write it using a
synchronous callback. The callback keeps the region alive. Use any pointer
derived from its span within that range and callback. Coordinate concurrent
access when two callbacks might write or read the same bytes.

```csharp
using var memory = new DemandPagedMemory(16 * 1024 * 1024);
memory.Access(8 * 1024 * 1024, 1, bytes => bytes[0] = 42);
```

Untouched bytes read as zero. Windows commits the pages of the requested
range before invoking the callback. Linux and macOS supply pages when they
are touched. Choose a maximum capacity at construction. For a block with a
changeable size, use `IResizableDirectMemory.Resize`.

## Mapped-file durability

`Flush()` flushes the whole mapped view. `Flush(offset, length)` flushes
the pages intersecting a byte range of `ReservedCapacity`, including
unaligned ranges. An empty range is a no-op, including at the end of the
reservation. On Windows, a view flush can return before the hardware cache
is written and does not flush file metadata.
[Windows view flush documentation][flush-view]

Use `Sync()` to flush the view and ask the operating system to persist
file data and metadata. The file keeps its current reserved length until
it is resized or disposed. The durability guarantee depends on the file
system and storage device honoring flush requests. A newly created file's
directory entry may require a separate directory sync on Unix.
[Linux file sync documentation][file-sync]

Explicit disposal of a writable mapping flushes the view, unmaps it,
truncates the file to `UsedCapacity`, and syncs the final file length.
I/O errors can propagate from `Dispose()`. Set `FlushOnDispose = false`
when constructing the mapping to truncate it without the explicit flush and
sync.
Temporary mapped files skip the disposal flush by default because they
are deleted on disposal.

`FlushAsync()` runs a view flush on the thread pool. Use
`FlushPeriodicallyAsync(interval, cancellationToken)` to start one
periodic view flush per mapping. The returned task reports flush errors
and stops on cancellation or disposal. Cancellation can prevent a flush
from starting. A native flush that has started runs to completion.
Coordinate writes through `Pointer` with flushes when you need a specific
set of writes to reach disk.

Read-only mappings treat flush and sync operations as no-ops.

[flush-view]:
    https://learn.microsoft.com/windows/win32/api/memoryapi/nf-memoryapi-flushviewoffile
[file-sync]:
    https://man7.org/linux/man-pages/man2/fsync.2.html

## Mapped-file diagnostics

Pass an `ILogger` to a file-mapped or temporary-file memory constructor to log
its file path and the byte counts involved in each operation. Logging is
disabled by default.

```csharp
using var memory = new FileMappedResizableDirectMemory(
    path, ResizableDirectMemoryBase.MinimumCapacity, logger);
```

Enable `Debug` to see reservation changes and truncations, or `Trace` to
also see mappings, flushes, syncs, unmaps, and sparse growth decisions.
Failures to resize or release a view are logged at `Warning`.

## Heap memory initialization

`HeapResizableDirectMemory` clears the initial reservation and newly reserved
bytes when the reservation grows. For a caller that overwrites these bytes,
pass `zeroInitialize: false` to skip clearing.

```csharp
using var memory = new HeapResizableDirectMemory(4096, zeroInitialize: false);
```

With clearing disabled, new bytes may contain stale data from a previous
allocation or uninitialized values. Write each byte before reading, copying,
or exposing it. A byte-level `Resize` can also expose bytes from previously
used space within the reservation.

`HeapResizableDirectMemory` accepts an `IHeapAllocator` as a fourth
constructor argument. Return the block address and its actual byte count.
The heap rejects short or misaligned allocations before accessing them.
Keep it alive until all blocks and copies have been released. The allocator
must honor the requested alignment and release blocks without throwing.
On resize the heap allocates a replacement before releasing the old block,
preserving the common prefix and retaining the old block on allocation failure.

Pass a power-of-two byte alignment to request an aligned address, for example
for SIMD. Alignment applies after growth, shrinking, and reallocation from
zero capacity. `ReservedCapacity` still reports the logical byte count.

```csharp
using var memory = new HeapResizableDirectMemory(
    4096, zeroInitialize: true, alignment: 64);
```

A heap allocation failure throws `AllocationException` with the original
`OutOfMemoryException` in `InnerException`. A failed heap resize keeps the
previous pointer, capacities, and contents.

## Size and reservation

Heap, file-mapped, and temporary-file memories have a positive byte
`GrowthStep`. Set it to `ResizableDirectMemoryBase.MinimumCapacity` for
page-sized increments. The default step of one byte gives exact growth.
Each growth adds the smallest whole number of steps to the current
reservation that meets the request.

```csharp
using var memory = new HeapResizableDirectMemory { GrowthStep = 1024 };
memory.Resize(memory.ReservedCapacity + 1); // Adds one 1024-byte step.
memory.Reserve(512); // Makes room for 512 additional bytes beyond Size.
memory.Resize(3); // Keeps the reservation.
memory.ShrinkToFit(); // Keeps exactly three bytes reserved.
```

Read `Size` for the used byte count and `ReservedCapacity` for the current
reservation. `Resize(size)` grows the reservation when needed. Initialize
newly used bytes before reading or exposing them. `Reserve(additional)` is
an extension on `IResizableDirectMemory` that ensures room beyond `Size`
without changing it. `ShrinkToFit()` releases all spare capacity, including
the whole reservation when `Size` is zero. Read `Pointer` again after a
reservation change.

The `ReservedCapacity` and `UsedCapacity` setters are obsolete and retain
their previous behavior. To migrate a reservation increase to a target
byte count, call `Reserve(target - memory.Size)`. To release spare capacity,
use `ShrinkToFit()`. To change the used byte count, use `Resize(size)` or
`TryGrow(additional)` for growth within the existing reservation.

## Capacity errors

- `CapacityOverflowException` means the byte count or rounded reservation
  exceeds an arithmetic, native, or backing-file limit.
- `OverGrowException` means setting `UsedCapacity` would exceed the
  reservation. `ToGrow` is the requested increase and `Available` is the spare
  capacity, both in bytes.
- `CapacityBelowUsedException` means a nonnegative reservation would discard
  used bytes. `RequestedCapacity` and `UsedCapacity` give the two byte counts.
- `AllocationException` wraps an `OutOfMemoryException` or `IOException`
  from a heap or backing-file operation. `InnerException` exposes the cause.

The capacity exceptions derive from `ArgumentOutOfRangeException`.
Negative capacity assignments also throw `ArgumentOutOfRangeException`.
`AllocationException` derives from `IOException` and preserves the error
code of an underlying `IOException`.

Use `TryGrow(additional)` to update the used byte count within the current
reservation. It returns `false` when the bytes exceed the available space.
Initialize the bytes before reading or exposing them.

## Typed resizable memory

Pass a pinnable `System.Memory<T>` to `ArrayMemoryAsDirectMemoryAdapter<T>`
to borrow a slice as fixed storage. Its typed view initially spans the slice.
Use `Clear()` to start empty and grow up to the slice length. Writes reach
the source directly. Keep the buffer and adapter alive until all views expire.

The concrete typed adapter (`new RawMemory<int>(storage)`) reports `Capacity`
and `SpareCapacity` in whole elements. On resizable storage, `ReserveExact`
takes an additional count and `SetCapacity` takes a total. Both bypass the
built-in growth step while respecting backend page sizes. Shrink the length
first if necessary. `ResizeWith` passes absolute indices to a factory on
growth. `ResizeZeroed` clears reused bytes and skips writes to already-zero
chunks of mapped files. Both truncate without filling on shrink.

Use `AsRawMemory<T>()` or `new RawMemory<T>(storage)` over a writable heap,
virtual, file-mapped, or temporary-file memory block. `T` is unmanaged. The adapter
adopts the existing used bytes as initialized elements and requires the used
byte count to be a multiple of the element size. Dispose the backing memory
when finished.

```csharp
using var storage = new HeapResizableDirectMemory();
IRawMemory<int> values = storage.AsRawMemory<int>();
values.GrowFilled(3, 42);
values.Shrink(2);
values.GrowZeroed(2); // The elements are now 42, 0, 0.
values.GrowWith(2, index => (int)index); // Appends 3 and 4.
Span<int> tail = values.Slice(3, 2);
```

`Length`, `Slice`, and all resize and reserve arguments use element counts.
`AsSpan()` views the whole initialized range when it fits in one span. Use
`Slice(start, length)` for smaller views at `long` indices. `GrowFrom(source)`
copies a span, including a slice of the same memory. `Resize(length, fill)`
fills new elements or truncates to the requested length. `Shrink`, `Truncate`,
and `Clear` change the logical length. `Reserve` makes room for additional
elements using the backing growth policy, and `ShrinkToFit` releases spare
bytes.

Typed growth initializes the newly used tail before publishing the new length,
including after a shrink within the same reservation. A failed `GrowWith`
factory leaves the original length in effect. Its factory receives the
absolute index of each new element and can inspect the existing elements.
Keep the backing memory alive while using spans, and reacquire spans after any
length or reservation change or failed resize attempt. Synchronize changes
through the adapter and the underlying storage, and make those changes outside
factory calls and reservation notifications. The byte-level `Resize`
and `TryGrow` APIs leave initialization to the caller.

## Distributed direct memory

`DistributedDirectMemory<T>` stores one logical array of unmanaged elements in
independently mapped or allocated segments. Supply a factory for heap, mapped,
or custom writable memory. `CreateFileBacked` places files round-robin in the
supplied directories. The directories can be on separate drives or on
different machines through file shares that support writable memory mapping
and file resizing.

```csharp
string[] paths = { firstStorageDirectory, secondStorageDirectory };
const int segmentLength = 1_024; // Elements per file.
long length;
using (var values = DistributedDirectMemory<int>.CreateFileBacked(
    segmentLength, paths, "values"))
{
    values.GrowFilled(2_000, 7);
    values[1_500] = 42;
    length = values.Length;
}

using var reopened = DistributedDirectMemory<int>.OpenFiles(
    segmentLength, paths, "values", length);
reopened.Push(19);
```

Save the length when closing the array, and reopen it with the original
element type, segment length, directory order, and file prefix. Use one
writer and keep the mounts available while the files are mapped. Call
`GetChunk` or `Slice` for a span within one segment, or `ForEachChunk` to
visit and modify multiple segments. If a growth request fails, previously
committed chunks remain available. A shrink releases segments that become
empty, and their file space can be reused by future growth.

Through `IRawMemory<T>`, `Reserve` prepares segments without adding elements.
`Shrink`, `Truncate` and `Clear` retain them until `ShrinkToFit`, and a failed
`GrowWith` restores the original length. `AsSpan` works on an empty array or
one initialized segment. It throws `NotSupportedException` when the elements
span separate allocations. Use `Slice` only within one segment.

The byte-oriented `DistributedDirectMemory` provides `ReadBytes` and
`WriteBytes` across segment boundaries. `GetPointerAt` returns an address
within its own segment. Reacquire addresses and spans after resizing.

## Shared memory

On a shared wrapper, `TryRead` and `TryWrite` return false immediately
when the lock is unavailable. They return true after the callback runs.
Recursive access is still an error.

Share one `SharedMemory<T>` instance to synchronize access to an `IRawMemory<T>`
over any writable backend. Read callbacks receive a `ReadOnlySpan<T>` under a
read lock; write callbacks receive a `Span<T>` under an exclusive write lock.
Growth, shrinking, reservation changes, and `Length` use the same lock.

```csharp
using var storage = new HeapResizableDirectMemory();
using var shared = new SharedMemory<int>(storage.AsRawMemory<int>());
shared.GrowZeroed(1);
Parallel.For(0, 100, _ => shared.Write(values => values[0]++));
int total = shared.Read(values => values[0]); // 100
shared.GrowWith(3, index => (int)index);
int[] snapshot = shared.Read(1, 3, values => values.ToArray());
```

`Read(start, length, callback)` and `Write(start, length, callback)` access a
range, including memory with more elements than one span can hold. A callback
can copy values into an array to keep a snapshot. The wrapper exposes no
pointer or span outside its callbacks, and read results cannot be ref structs.
Keep any source passed to `GrowFrom` stable until that call finishes.

Callbacks are synchronous and must not reenter the wrapper, including through
`Length`, growth factories, or backing-storage event handlers. Reentry throws
`LockRecursionException`, so it cannot resize storage while a callback holds a
span. Exceptions release the lock and propagate to the caller. Writes already
performed remain visible; initialization failures follow the backing
`IRawMemory<T>` behavior.

The caller owns the backing storage. Keep it alive, route all concurrent
access through the same wrapper, and finish all calls before disposing the
wrapper and then the storage. Disposing the wrapper releases only its lock and
must not run concurrently with other calls. To keep an optional weak handle,
use `WeakReference<SharedMemory<T>>` and `TryGetTarget` to obtain a strong
reference for a call; a weak reference does not manage disposal.

## Reservation events

`IResizableDirectMemory.PointerChanged` lets callers refresh cached
addresses when a successful change to `ReservedCapacity` moves the block.
`CapacityChanged` reports every successful change to the reservation in
bytes. Both events carry the old and new values and run synchronously after
the resize commits. The pointer event runs first when the address changes.
Treat the old address only as a value for comparison. Handler exceptions
propagate after the resize has committed. If a failed resize still moves the
block, `PointerChanged` runs before the resize exception propagates and
`CapacityChanged` does not run. If that handler throws, an
`AggregateException` contains the resize exception and then the handler
exception.

```csharp
using IResizableDirectMemory memory = new HeapResizableDirectMemory();
var cached = memory.Pointer;
memory.PointerChanged += (_, current) => cached = current;
memory.ShrinkToFit();
```

## Array memory

Use [`FunctionArrayMemory<T>`](https://github.com/linksplatform/Memory/blob/main/examples/function-memory/Program.cs)
for an indexed view that computes each read on demand. Pass an element count,
a reader and optionally a writer. Without a writer the view is read-only.
To retain edits, have the writer update state shared with the reader.

`IArrayMemory<T>.Length` counts complete elements and is the bound for
indexed reads. `IMemory.Size` reports the number of bytes, including any
trailing bytes in a file or direct-memory block. `ArrayMemory<T>` takes the
element count as its constructor argument.

Reading a negative index or an index at or beyond `Length` throws
`ArgumentOutOfRangeException`. Writing to `FileArrayMemory<T>` at or beyond
`Length` extends the file to hold the new element.

`FileArrayMemory<T>.Read(index, destination)` fills a `Span<T>` with consecutive
elements and throws `ArgumentOutOfRangeException` if the range extends beyond
`Length`. An empty read can start at `Length`. `Write(index, source)` writes a
`ReadOnlySpan<T>` and extends the file as needed. An empty write leaves the file
unchanged. Both methods use element indices and the same binary representation
as the indexer, for value types without managed references.

On a shared `FileArrayMemory<T>` instance, threads can access disjoint ranges
concurrently. The instance serializes writes that extend the file. Synchronize
overlapping ranges when any access is a write. A full `ToArray()` snapshot
excludes other transfers for its duration.

Pass an optional `ILogger` to the path constructor for append,
length and sync diagnostics. Offsets and lengths are bytes. Logging is off
by default. Log callbacks must avoid reentering the array.

`Push(value)` appends one element under the same instance lock used for
length changes. It returns the assigned index and replaces any partial
trailing element. `SetLength(count)` truncates or extends in elements.
`ToArray()` copies all complete elements. `Sync()` waits for active transfers
and requests a disk flush. Coordinate access through separate handles.
For temporary storage pass a `FileStream` opened with
`FileMode.CreateNew` and `FileOptions.DeleteOnClose`.

See the [changelog](https://github.com/linksplatform/Memory/blob/main/CHANGELOG.md)
for recent releases and the
[earlier C# changelog](https://github.com/linksplatform/Memory/blob/main/csharp/CHANGELOG.md)
for migration guidance on older versions.

## Fixed allocations

Use `HeapFixedDirectMemory` for zeroed RAM or
`FileMappedFixedDirectMemory(path, capacity)` for persistent storage.
Both allocate at least one system page. A mapping covers
the entire existing file and rounds up to whole pages. Its full size persists on
close. Choose a byte budget explicitly. A mapping does not guarantee resident RAM
or physical disk space for every page.

```csharp
using var block = new HeapFixedDirectMemory(64 * 1024);
var values = block.AsRawMemory<int>();
values.Clear();
values.GrowFrom([3, 5]);
values.GrowZeroed(2);
```

Each typed view initially covers the full block, which must contain a whole
number of elements. Its logical length is local to the view. Views share bytes.
Growth past capacity throws `OverGrowException` and `ShrinkToFit` keeps the
allocation. Keep the owner alive while using pointers and spans.
