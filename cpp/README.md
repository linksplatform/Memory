<!-- markdownlint-disable-next-line MD043 -->
# C++ memory

Install [Platform.Memory.TemplateLibrary](https://www.nuget.org/packages/Platform.Memory.TemplateLibrary)
or restore a [Conan release](#conan-releases). Include `Platform.Memory.h`
and use the `Platform::Memory` namespace. See the [public headers](https://github.com/linksplatform/Memory/tree/main/cpp/Platform.Memory)
for signatures and the [documentation home](https://linksplatform.github.io/Memory/)
for other languages.

Build with C++23 and a standard library providing `std::jthread` and stop
tokens. On macOS, use Xcode 26 or newer; CI selects Xcode 26.3 on both Intel
and ARM runners. Link the in-tree CMake target `Platform.Memory.Library`
or the Conan package to inherit the required threading dependency.

```cpp
#include <Platform.Memory.h>

int main()
{
    Platform::Memory::HeapResizableDirectMemory storage;
    auto numbers = Platform::Memory::AsRawMemory<int>(storage);
    numbers.GrowFilled(3, 7);
    numbers.AsSpan()[1] = 42;
}
```

Use [typed storage](#typed-resizable-memory) for initialized growth,
[fixed allocations](#fixed-allocations) for stable capacity,
[shared memory](#shared-memory) for concurrent callbacks and
[asynchronous memory](#asynchronous-memory) for queued I/O.

## Anonymous virtual memory

`VirtualResizableDirectMemory` reserves address space on Windows, Linux
and macOS. `Size()` counts used bytes and `ReservedCapacity()` counts
accessible whole pages. Fresh pages are zeroed. Initialize reused bytes
before reading them. Pass a positive maximum byte count after the initial
reservation to keep the address stable until release. Otherwise growth
may relocate the block. `ShrinkToFit()` releases spare whole pages and
releases the mapping at size zero.

`VirtualArrayMemory<T>` takes a fixed capacity and an optional initial
length, both in elements. Length defaults to capacity. Use trivially
copyable elements with a valid all-zero representation. `Get`, `Set` and
indexing check bounds. `Resize` fills newly exposed elements.
`MappedVirtualResizableDirectMemory` and `MappedVirtualArrayMemory` accept
a custom reservation type.

```cpp
VirtualArrayMemory<int> array{1024, 0};
array.Resize(3, 7);
array[1] = 42;
```

## Mapped files

Use `TemporaryFileMappedResizableDirectMemory` for scratch storage. It
creates its own file and removes it during cleanup. For persistent data,
pass a path to the mapped block below.

`FileMappedResizableDirectMemory` stores the native-endian bytes of the values
without a header. See the [shared format](https://github.com/linksplatform/Memory/blob/main/README.md#mapped-file-format).

On open, `Size()` is the existing length in bytes. The initial
reservation is the smallest whole number of system pages that fits the
existing file and the requested minimum, with at least one page reserved.
If the rounded reservation exceeds the supported capacity, the constructor
throws `std::length_error` before resizing the file.
Use `Resize(bytes)` to record the number of initialized bytes before closing.
`Close()` flushes and unmaps the view before truncating to that length.
Closing again is harmless, and the destructor attempts the same operation
when the owner leaves scope. Call `Close()` explicitly to handle errors.

A reservation change resizes the working file and maps the resulting range.
A zero reservation releases the view. A successful resize may
change `Pointer()`. If creating a replacement view fails on POSIX, the
current pointer stays valid and file growth is rolled back. Windows growth
also rolls back an extension if creating the new view fails; doing so may
require releasing and recreating the previous view. Reacquire the pointer
after a failed Windows resize.
For truncation, Windows requires releasing the view before changing the file
size. If the shrink fails, the class tries to recreate the previous view
at its original address. Read `Pointer()` again after a Windows shrink attempt.
If Windows also rejects the recovery mapping, `Pointer()` is null and the
resize reports the recovery error.

For a typed array, compute the element count as `Size() / sizeof(T)`
after checking for a whole number of elements. An empty file represents zero
elements. See the [fixture check](https://github.com/linksplatform/Memory/blob/main/examples/mapped-file-interop/README.md).

## Heap memory initialization

`HeapResizableDirectMemory` clears the initial reservation and newly reserved
bytes when the reservation grows. Use `ConfigurableHeapResizableDirectMemory<>`
to select the setting per instance. It also clears by default. Pass
`HeapMemoryInitialization::Uninitialized` for a caller that writes the new bytes.

```cpp
using namespace Platform::Memory;
ConfigurableHeapResizableDirectMemory<> memory{4096, HeapMemoryInitialization::Uninitialized};
```

With clearing disabled, new bytes may contain stale data from a previous
allocation or uninitialized values. Write each byte before reading, copying,
or exposing it. `Resize()` can also expose previously used bytes within
the reservation.

Copies reserve the same capacity and copy the used bytes. Copies and moves
carry the source's initialization setting and growth step. Moving transfers
the block and leaves the source empty with its original initialization setting
and the default growth step.
The configurable type accepts the same optional interfaces and callback
support as the default heap type.

## Demand-paged memory

Use `DynamicMemory` for automatic growth and reclamation within a fixed
address range. Omit the path for RAM. With a new file, this example grows
it to 8,193 bytes and then shrinks it to zero.

```cpp
Platform::Memory::DynamicMemory store{16 * 1024 * 1024, "store.bin"};
store.Access(8192, 1, [](auto bytes) {
    auto& value = bytes[0];
    value = std::byte{42};
});
store.Access(8192, 1, [](auto bytes) { *bytes.data() = std::byte{}; });
```

Keep pointers and references inside the synchronous callback. Use one
access at a time and give the instance exclusive use of its file. RAM
access scans the affected pages and releases those that are entirely zero.
File access saves the range on normal return and trims a cleared tail.
Clearing a value after a large gap can require reading back through the gap.

`DemandPagedMemory` owns a volatile byte region of fixed `Capacity()`.
Get a checked span with `Bytes(offset, length)`. The region stays at the
same address during the owner's lifetime. Keep spans and pointers within
their ranges and coordinate overlapping reads, writes, and destruction.

```cpp
Platform::Memory::DemandPagedMemory memory{16 * 1024 * 1024};
memory.Bytes(8 * 1024 * 1024, 1)[0] = std::byte{42};
```

Untouched bytes read as zero. Windows commits the pages of the requested
range before returning the span. Linux and macOS supply pages when they are
touched. Choose a maximum capacity at construction. Use `Resize()` on a
resizable memory type when the block needs a changeable size.

## Size and reservation

Heap, file-mapped, and temporary-file memories have a positive byte
`GrowthStep()`. Set it with `GrowthStep(bytes)`, using the memory type's
`MinimumCapacity` for page-sized increments. The default step of one byte
gives exact growth. Each growth adds the smallest whole number of steps to
the current reservation that meets the request.

```cpp
Platform::Memory::HeapResizableDirectMemory memory;
memory.GrowthStep(1024);
memory.Resize(memory.ReservedCapacity() + 1); // Adds one 1024-byte step.
memory.Reserve(512); // Makes room for 512 additional bytes beyond Size().
memory.Resize(3); // Keeps the reservation.
memory.ShrinkToFit(); // Keeps exactly three bytes reserved.
```

Read `Size()` for the used byte count and `ReservedCapacity()` for the
current reservation. `Resize(size)` grows the reservation when needed.
Initialize newly used bytes before reading or exposing them.
`Reserve(additional)` ensures room beyond `Size()` without changing it.
`ShrinkToFit()` releases all spare capacity, including the whole reservation
when `Size()` is zero. Read `Pointer()` again after a reservation change.

The two capacity setter overloads are deprecated and retain their previous
behavior. To migrate a reservation increase to a target byte count, call
`Reserve(target - memory.Size())`. To release spare capacity, use
`ShrinkToFit()`. To change the used byte count, use `Resize(size)`.

## Array memories

Use [`FunctionArrayMemory<T>`](https://github.com/linksplatform/Memory/blob/main/examples/function-memory/main.cpp)
for an indexed view that computes each read on demand. Pass an element count,
a reader and optionally a writer. Without a writer the view is read-only.
To retain edits, have the writer update state shared with the reader.

`IArrayMemory<T>` mirrors the C# interface. `Size()` is the size in bytes and
`Length()` is the number of complete elements. `Size()`, `Length()` and
`Get(index)` are `const`, so a `const IArrayMemory<T>&` can be read but not
written. `Get(index)` throws `std::out_of_range` when `index >= Length()`.
`Set(index, value)` follows each implementation's storage rules.

`operator[]` on the interface is the C# indexer. The `const` overload returns a
copy of the element through `Get`. The non-`const` overload returns a proxy
that reads through `Get` and writes through `Set`, so both are bounds-checked.
The concrete classes hide these with an `operator[]` suited to their storage:
`ArrayMemory` and `DirectMemoryAsArrayMemoryAdapter` return unchecked
references, like `std::vector`, and `FileArrayMemory` returns a proxy.

`ArrayMemory<T>` stores `T` values in a `std::vector<T>`. `Set` rejects indices
at or past `Length()`.

`DirectMemoryAsArrayMemoryAdapter<T, TMemory>` views a direct memory block of
type `TMemory` as an array of trivially copyable `T`. `TMemory` is any
`CDirectMemory` type, for example `HeapResizableDirectMemory`, or
`IDirectMemory` to wrap any memory that implements that interface. Like
`where TElement : struct` in C#, the template is constrained with
`requires std::is_trivially_copyable_v<T>`, so other element types do not
compile. It does not own the block, which must
outlive the adapter. `Size()` and `Length()` follow the block's current
`Size()`, so trailing bytes of an incomplete element are not counted.
The constructor throws `std::invalid_argument` unless the size at that moment
is a whole number of elements. `Get` and `Set` check the index and copy bytes
with `std::memcpy`. `operator[]` returns a reference into the block and is
invalidated by any reallocation.

Like `ObjectName` in C#, the adapter, `FileArrayMemory`,
`HeapResizableDirectMemory`, `FileMappedResizableDirectMemory` and
`TemporaryFileMappedResizableDirectMemory` have an `ObjectName()` member that
describes the object, for example `Heap stored memory block at 0x5600...
address.` The file-backed classes include it in their error messages.

### Direct access to array memory

For trivially copyable elements, borrow contiguous array storage as follows.

```cpp
ArrayMemory<int> source(2);
ArrayMemoryAsDirectMemoryAdapter<int, IDirectMemory> view(source);
static_cast<int*>(view.Pointer())[1] = 42; // source.Get(1) now returns 42
```

Keep the array alive and in place until the last pointer use. Packed
`vector<bool>` storage cannot supply a live address.

For any `CArrayMemory` source, use
`ArrayMemoryAsDirectMemoryAdapterGeneral<T, TMemory, IDirectMemory>`.
Omit the last base to use static dispatch. This owns a contiguous copy of
the complete elements. Keep the source alive and exclusively borrowed.
Call `SyncToArrayMemory()` to replace the source elements. The destructor
discards pending edits so I/O failures can be handled at the call site.
A changed length rejects synchronization. An I/O failure may leave partial
writes. Pass `true` as the second constructor argument for a read-only
snapshot that skips synchronization. Both adapters report bytes and return
a null pointer for empty storage. Never reassign the pointer reference.

## Distributed direct memory

`DistributedDirectMemory<T>` stores one logical array in separately allocated
segments. The constructor accepts a factory for new empty segments, including
heap and custom backends. `CreateFileBacked` places files round-robin across
directories on separate drives or writable file shares on different machines.

```cpp
using Memory = Platform::Memory::DistributedDirectMemory<int>;
const std::vector<std::filesystem::path> paths{firstStorageDirectory, secondStorageDirectory};
constexpr std::size_t segmentLength = 1024; // Elements per file.
std::size_t length;
{
    auto values = Memory::CreateFileBacked(segmentLength, paths, "values");
    values.GrowFilled(2000, 7);
    values[1500] = 42;
    length = values.Length();
}
auto reopened = Memory::OpenFiles(segmentLength, paths, "values", length);
reopened.Push(19);
```

Save the length when closing the array, and use the original element type,
segment length, directory order, and prefix when reopening. Keep one writer
and use mounts that support writable mapping and file resizing. Use `Chunk`
for a contiguous span in one segment and `Chunks` or `Elements` for traversal
across the array. If growth fails, previously committed chunks remain usable.
Reacquire references and spans after resizing.

## Static polymorphism

The concepts `CMemory<T>`, `CDirectMemory<T>`, `CResizableDirectMemory<T>` and
`CArrayMemory<T, TElement>` describe the same members as the `I*` interfaces.
Generic code that takes a constrained template parameter calls members without
virtual dispatch. Every memory class and interface in this library satisfies
its concept.

```cpp
template <Platform::Memory::CResizableDirectMemory TMemory>
std::size_t SpareCapacity(const TMemory& memory)
{
    return memory.ReservedCapacity() - memory.Size();
}
```

Dynamic polymorphism is optional. Each class takes a trailing list of base
interfaces, `TBase...`, and derives from exactly those. By default the list
is empty, so the classes have no virtual members and no vtable pointer:

- `HeapResizableDirectMemory`, `FileMappedResizableDirectMemory` and
  `TemporaryFileMappedResizableDirectMemory` are aliases of
  `BasicHeapResizableDirectMemory<>`, `BasicFileMappedResizableDirectMemory<>`
  and `BasicTemporaryFileMappedResizableDirectMemory<>`. Pass
  `IResizableDirectMemory` to opt in, for example
  `BasicHeapResizableDirectMemory<IResizableDirectMemory>`.
- `ArrayMemory<T, TBase...>` and `FileArrayMemory<T, TBase...>` opt in with
  `IArrayMemory<T>`, for example `ArrayMemory<T, IArrayMemory<T>>`.
- `DirectMemoryAsArrayMemoryAdapter<T, TMemory, TBase...>` opts in with
  `IArrayMemory<T>` and `IDirectMemory`.

Pass an interface when you need to store memories of different types behind
one reference or pointer:

```cpp
using namespace Platform::Memory;

std::unique_ptr<IResizableDirectMemory> memory =
    std::make_unique<BasicHeapResizableDirectMemory<IResizableDirectMemory>>();
auto spare = SpareCapacity(*memory); // TMemory = IResizableDirectMemory.
```

The interfaces declare a virtual destructor, so deleting through them is safe.
Without an interface in `TBase`, the classes do not convert to interface
references and their destructors are not virtual: delete a
`TemporaryFileMappedResizableDirectMemory` through its own type, not through a
`FileMappedResizableDirectMemory` pointer.

`ResizableDirectMemoryBase<TSelf, TBase...>` stores the pointer and capacities
for resizable memories. It uses the curiously recurring template pattern: when
the reserved capacity changes it calls `TSelf::OnReservedCapacityChanged(old,
new)` without virtual dispatch. A derived class passes itself as `TSelf` and
can keep the hook private by declaring the base a friend.

## Reservation callbacks

`IResizableDirectMemory` provides `SetPointerChangedCallback` and
`SetCapacityChangedCallback`. For static dispatch, pass
`ResizableDirectMemoryNotifications` as a base. The default concrete
aliases compile out callback storage and dispatch.

```cpp
using namespace Platform::Memory;

BasicHeapResizableDirectMemory<ResizableDirectMemoryNotifications> memory;
auto* cached = static_cast<std::byte*>(memory.Pointer());
memory.SetPointerChangedCallback([&cached](void*, void* current)
{
    cached = static_cast<std::byte*>(current);
});
memory.ShrinkToFit();
```

The callbacks run synchronously after a successful change to
`ReservedCapacity()`. Each receives the old and new values. The pointer
callback runs first when the address changes. Treat the old address only as a
value for comparison. Each setter replaces its registration and accepts an
empty callback to clear it. Registrations stay with the instance during copy
and move. Callback exceptions propagate after the resize has committed. If a
failed resize still moves the block, for example when Windows restores a view
at another address, the pointer callback runs before the resize error
propagates and the capacity callback does not run. An exception from that
pointer callback propagates instead of the resize error.

## File arrays

`FileArrayMemory<T>` opens or creates a binary file of trivially copyable `T`
values in their native representation. It is constrained to trivially
copyable `T` in the same way as the adapter. `Size()` is the file length in
bytes. `Length()` counts complete elements, so a trailing partial element is
excluded. Assigning to `memory[index]` or calling `Set(index, value)` writes at
`index * sizeof(T)` and can extend the file. An index proxy refers to its
element for as long as the array is alive. On a `const` array, `memory[index]`
returns the element. Reading at or past `Length()` throws
`std::out_of_range`. I/O errors throw `std::ios_base::failure`. A
caller-supplied stream should be opened for binary read and write with random
access. Individual operations are serialized. Synchronize compound
read-modify-write sequences externally.

Pass an optional `FileMappedMemoryLog` to the path constructor for append,
length and sync diagnostics. Offsets and lengths are bytes. Logging is off
by default. Log callbacks must avoid reentering the array.

`Push(value)` appends one element under the same instance lock used for
length changes. It returns the assigned index and replaces any partial
trailing element. `SetLength(count)` truncates or extends in elements.
`ToArray()` copies all complete elements. `Sync()` waits for active transfers
and requests a disk flush. Coordinate access through separate handles.
Use the path constructor or `FileArrayMemory<T>::Temporary()` for
`SetLength` and `Sync`. A supplied C++23 stream has no portable native
descriptor, so these two operations throw `std::logic_error` on that
constructor. Temporary arrays remove their backing file on close.

## Conan releases

C++ releases starting with 0.2.2 include `platform.memory_<version>.conan.tgz`
alongside the source ZIP. Restore the package with Conan 2 using
`conan cache restore platform.memory_<version>.conan.tgz`. Add
`platform.memory/<version>` to your Conan requirements, install with a C++23
Conan profile, and link the CMake target `Platform.Memory::Platform.Memory`.

The **Deploy new cpp version** workflow can build and test these artifacts via
manual dispatch on a branch. Merging a C++ changelog fragment into `main`
starts a release. To retry a failed release, dispatch the workflow from
`main` with **publish** selected. See the [changelog fragment guide](https://github.com/linksplatform/Memory/blob/main/changelog.d/README.md).

## Typed resizable memory

`RawMemory<T, TMemory>` is the C++ counterpart of C# `RawMemory<T>`.
`AsRawMemory<T>(storage)` deduces `TMemory`. `T` must be trivially copyable,
and the backing pointer must satisfy `alignof(T)`. All lengths, slices,
growth and reservation arguments count elements. The wrapper borrows its
storage; destroy it before the backing owner.

```cpp
HeapResizableDirectMemory storage;
auto values = AsRawMemory<int>(storage);
values.GrowFilled(3, 42);
values.Shrink(2);
values.GrowZeroed(2); // 42, 0, 0, including reused reservation bytes.
values.GrowWith(2, [](std::size_t index) { return static_cast<int>(index); });
values.GrowFrom(values.AsSpan()); // Safe even when the reservation moves.
```

`AsSpan()` and `Slice(start, length)` expose initialized elements.
`Resize(length, fill)` initializes growth; `Shrink`, `Truncate`, and `Clear`
change the logical length. `Reserve` and `ShrinkToFit` use the backing growth
policy. Initialization completes before publishing the new length. If a
factory throws, the original length remains, although reservation and bytes
beyond that length may have changed. A factory may read old elements; it must
not change the backing length or reservation. Reacquire spans after any
reservation change or failed resize attempt.

Pass `std::span<T>` to `ArrayMemoryAsDirectMemoryAdapter<T>`
to borrow a slice as fixed storage. Its typed view initially spans the slice.
Use `Clear()` to start empty and grow up to the slice length. Writes reach
the source directly. Keep the buffer and adapter alive until all views expire.

The concrete typed adapter (`AsRawMemory<int>(storage)`) reports `Capacity`
and `SpareCapacity` in whole elements. On resizable storage, `ReserveExact`
takes an additional count and `SetCapacity` takes a total. Both bypass the
built-in growth step while respecting backend page sizes. Shrink the length
first if necessary. `ResizeWith` passes absolute indices to a factory on
growth. `ResizeZeroed` clears reused bytes and skips writes to already-zero
chunks of mapped files. Both truncate without filling on shrink.

Pass `IRawMemory<T>` in the trailing base list for dynamic dispatch:
`RawMemory<int, HeapResizableDirectMemory, IRawMemory<int>>`.
The default type has no virtual dispatch.

## Shared memory

`SharedMemory<T, TMemory>` borrows typed memory and synchronizes all access
through one reader/writer lock. `Read(callback)` passes `std::span<const T>`;
`Write(callback)` passes `std::span<T>` with exclusive access. Both have
`(start, length, callback)` overloads. Growth, shrink, reserve and `Length`
use the same lock. The default `TMemory` is `IRawMemory<T>`.

Callbacks run synchronously. Return an owned value or snapshot, and never
retain a span, iterator or reference into the block. Pointer, reference and
span results are rejected at compile time. Reentering the same wrapper throws
`std::logic_error` before locking, including through a factory or reservation
callback. Exceptions release the lock; writes already made remain visible.
Keep append sources stable for the call and route all concurrent access
through the same wrapper. Finish calls before destroying it or its storage.
Use `std::shared_ptr` and `std::weak_ptr` for shared or weak wrapper handles.

The [typed/shared example](https://github.com/linksplatform/Memory/tree/main/examples/cpp-typed-memory)
is built and run by CTest when tests are enabled.

On a shared wrapper, `TryRead` and `TryWrite` return false immediately
when the lock is unavailable. They return true after the callback runs.
Recursive access is still an error.

## Asynchronous memory

`AsyncMemory<T>::CreateAsync(factory)` returns a future owning an asynchronous
memory wrapper. The factory returns an owning smart pointer to writable
resizable storage. Creation, access and cleanup all run on one dedicated
worker thread. Requests execute in submission order; coordinate concurrent
callers if a particular ordering matters.

```cpp
auto memory = AsyncMemory<int>::CreateAsync([]
{
    return std::make_unique<HeapResizableDirectMemory>();
}).get();
memory->GrowAsync(3, 7).get();
auto snapshot = memory->ReadAsync(0, 3).get();
memory->DisposeAsync().get();
```

Use `WithAsync` for a compound operation on the typed backend. The callback
runs synchronously on the worker. Return an independent result, keep all
views within the callback, and never wait on the same worker or dispose
the backend from inside the callback.

Use `GrowZeroedAsync` to append zeroed elements and `ShrinkAsync` to remove
a count from the end. `SyncAsync` queues a view flush and file sync on
built-in mappings. A custom typed backend controls durability through its
flush callback. Without one, synchronization on that backend is a no-op.

`GetLengthAsync`, `WriteAsync`, `ResizeAsync`, `ReserveAsync`,
`ShrinkToFitAsync` and `FlushAsync` return futures. Reads return independent
vectors. Writes copy input on submission, so the caller may reuse its source
immediately. A custom typed backend can use the three-argument factory with
cleanup and flush callbacks; the two-argument overload uses no flushing.
`DisposeAsync` rejects new requests and drains accepted ones before releasing
the backend. Repeated disposal shares its result, including cleanup errors.
Destruction also waits and joins the worker. Use explicit disposal to observe
cleanup failures. Keep the owned backend private to this wrapper.
If initialization and cleanup both fail, `MemoryCleanupException` retains
both `OperationException` and `CleanupException` as exception pointers.

## Heap alignment and capacity errors

`ConfigurableHeapResizableDirectMemory<>` accepts a pointer to a
`std::pmr::memory_resource` as a fourth constructor argument.
Keep it alive until all blocks and copies have been released. The allocator
must honor the requested alignment and release blocks without throwing.
On resize the heap allocates a replacement before releasing the old block,
preserving the common prefix and retaining the old block on allocation failure.

For aligned storage, use the configurable heap alias and pass a power-of-two
alignment as the third argument. Default heap instances retain their original
size and initialization policy.

```cpp
ConfigurableHeapResizableDirectMemory<> storage{
    4096, HeapMemoryInitialization::Zero, 64};
```

`Alignment()` reports the requested alignment. Copy, move, growth, shrinking,
and reallocation from zero preserve it. Failed allocation leaves the old
block and capacities intact. Capacity arithmetic throws
`CapacityOverflowException` (a `std::length_error`), a reservation below the
used bytes throws `CapacityBelowUsedException` (a `std::invalid_argument`),
and setting used capacity beyond the reservation throws `OverGrowException`
(also a `std::invalid_argument`). The latter two expose the same byte-count
fields as C#. Heap allocation failures throw `AllocationException`, derived
from `std::bad_alloc`, and retain `InnerException`. File I/O failures retain
C++ system error codes through `std::system_error` or `filesystem_error`.
`TryGrow(additional)` changes the used byte count only if it fits. The caller
must initialize new bytes when using this byte-level operation.

## Mapping backends and read-only views

`IMapper` maps caller-owned native file handles into movable `FileMapping`
RAII views. Unmapping is idempotent and does not explicitly flush or close
the handle. `MemoryMappedFileMapper` uses the existing mio backend on POSIX
and native Windows views. `NativeMapper` uses native mappings, including
Linux's optional `mremap` fast path for growth. Supply a shared mapper to
select or test a backend:

```cpp
FileMappedResizableDirectMemory writer{
    path, std::make_shared<NativeMapper>(), FileAccess::ReadWrite};
FileMappedResizableDirectMemory reader{otherPath, FileAccess::Read};
auto values = reader.AsReadOnlySpan<std::uint64_t>();
```

For compile-time mapper selection, pass `BasicNativeMapper<>` or
`BasicMemoryMappedFileMapper<>` to the corresponding `WithMapper` template.
The mapper and memory interfaces are independent. For example, the following
memory supports runtime dispatch while its mapper has no virtual functions.

```cpp
TemporaryFileMappedResizableDirectMemoryWithMapper<
    BasicNativeMapper<>, IResizableDirectMemory> storage;
IResizableDirectMemory& memory = storage;
memory.Resize(64);
```

The existing `NativeMapper` and `MemoryMappedFileMapper` names select
`IMapper` for injection into the existing mapped-memory constructors.

Read-only mappings require an existing file, reserve its exact length,
including zero, and preserve its bytes and length on close. `IsReadOnly()`
is also available through `IResizableDirectMemory`. Size changes are rejected.
`RawMemory` requires writable storage. Read-only views expose whole elements
and also have `(byteOffset, length)` overloads. Check whole-element length if
your file format requires it. Do not write through a read-only mapping's raw
pointer. Keep mappings alive and coordinate file changes while using spans.

## Durability and diagnostics

`Flush()` flushes the view; `Flush(offset, length)` flushes the pages
intersecting a byte range of the reservation. Unaligned and empty ranges are
supported. `Sync()` additionally asks the OS to persist file data and metadata.
An explicit writable `Close()` flushes, unmaps, truncates to `Size()`, then
syncs the final file length. Set `FlushOnDispose = false` to skip explicit
flush and sync; temporary mappings use that setting by default. Read-only
mappings treat valid flush and sync requests as no-ops.

`FlushAsync(stopToken)` returns a shared future; cancellation can prevent a
flush from starting. `FlushPeriodicallyAsync(interval, stopToken)` starts one
periodic task and returns a future that reports completion or an I/O failure.
After a periodic task completes, another can be started. Cancellation wakes
the timer immediately, including when its interval is long.
Close, destruction and move stop the periodic task and wait for accepted
background flushes before releasing the view. Flushes and remapping serialize
internally. Coordinate pointer writes externally when a particular set of
writes must reach disk. Once started, native I/O runs to completion.

Durability depends on the file system and hardware honoring flush requests.
Windows view flushing alone does not flush metadata or the hardware cache;
see [FlushViewOfFile](https://learn.microsoft.com/windows/win32/api/memoryapi/nf-memoryapi-flushviewoffile).
Creating a file may require a separate directory sync on Unix. Windows uses
sparse files when supported; POSIX file growth uses `ftruncate` without
writing every byte.

Pass a `FileMappedMemoryLog` callback as the last constructor argument to
observe mapping, unmapping, resizing, range flush, sync, sparse decisions and
failures. Logging is disabled by default. Events contain level, operation,
path, offset and byte count; copy any values retained after the callback.
Logging exceptions are suppressed. A logger must not reenter its memory.

`FileArrayMemory<T>::Read(index, span)` and `Write(index, span)` transfer bulk
elements. Reads require complete elements; writes can extend the file.
Empty reads may start at `Length()`, and empty writes preserve the file.
Shared instances serialize stream operations and extension, including single
element access, so disjoint ranges are safe across threads. This preserves
the caller-supplied `std::fstream` constructor as well as path-based access.

## Fixed allocations

`HeapFixedDirectMemory` allocates zeroed bytes.
`FileMappedFixedDirectMemory(path, capacity)`
keeps the larger of the requested capacity and the file length, rounded up to
whole pages. Both allocate at least one system page and satisfy
`CFixedDirectMemory`.
The address and capacity stay fixed for the owner's lifetime.
For runtime selection, use `BasicHeapFixedDirectMemory<IFixedDirectMemory>`
or `BasicFileMappedFixedDirectMemory<IFixedDirectMemory>` through an
`IFixedDirectMemory&`. Its pointer accessors return addresses by value so
callers cannot replace the backing pointer.

```cpp
HeapFixedDirectMemory block(64 * 1024);
auto values = AsRawMemory<int>(block);
values.Clear();
values.GrowFilled(4, 42);
```

Each view starts with the entire allocation as whole elements. Views share
bytes and track logical length independently. Growth beyond capacity throws
`OverGrowException`. Neither shrinking nor `ShrinkToFit()` releases storage.
Destroy views before the owner. Closing a mapping preserves its full capacity.
