<!-- markdownlint-disable-next-line MD043 -->
# C++ mapped files

`FileMappedResizableDirectMemory` stores the native-endian bytes of the values
without a header. See the [shared format](../README.md#mapped-file-format).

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
change `Pointer()`. If creating a replacement view fails on POSIX or during
Windows growth, the current pointer stays valid. A failed Windows growth
can leave the working file longer until the next successful resize or close.
For truncation, Windows requires releasing the view before changing the file
size. If the shrink fails, the class tries to recreate the previous view
at its original address. Read `Pointer()` again after a Windows shrink attempt.
If Windows also rejects the recovery mapping, `Pointer()` is null and the
resize reports the recovery error.

For a typed array, compute the element count as `Size() / sizeof(T)`
after checking for a whole number of elements. An empty file represents zero
elements. See the [fixture check](../examples/mapped-file-interop/README.md).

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
`UsedCapacity()`, so trailing bytes of an incomplete element are not counted.
The constructor throws `std::invalid_argument` unless the size at that moment
is a whole number of elements. `Get` and `Set` check the index and copy bytes
with `std::memcpy`. `operator[]` returns a reference into the block and is
invalidated by any reallocation.

Like `ObjectName` in C#, the adapter, `FileArrayMemory`,
`HeapResizableDirectMemory`, `FileMappedResizableDirectMemory` and
`TemporaryFileMappedResizableDirectMemory` have an `ObjectName()` member that
describes the object, for example `Heap stored memory block at 0x5600...
address.` The file-backed classes include it in their error messages.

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
access. Synchronize concurrent access to the same instance externally.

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
