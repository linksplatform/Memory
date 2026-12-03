<!-- markdownlint-disable-next-line MD043 -->
# C++ mapped files

`FileMappedResizableDirectMemory` stores the native-endian bytes of the values
without a header. See the [shared format](../README.md#mapped-file-format).

On open, `UsedCapacity()` is the existing length in bytes. The initial
reservation is the smallest whole number of system pages that fits the
existing file and the requested minimum, with at least one page reserved.
If the rounded reservation exceeds the supported capacity, the constructor throws
`std::length_error` before resizing the file.
Set `UsedCapacity(bytes)` to the number of initialized bytes before closing.
`Close()` flushes and unmaps the view before truncating to that length.
Closing again is harmless, and the destructor attempts the same operation
when the owner leaves scope. Call `Close()` explicitly to handle errors.

`ReservedCapacity(bytes)` resizes the working file and maps the requested
byte range. A zero reservation releases the view. A successful resize may
change `Pointer()`. If creating a replacement view fails on POSIX or during
Windows growth, the current pointer stays valid. A failed Windows growth
can leave the working file longer until the next successful resize or close.
For truncation, Windows requires releasing the view before changing the file
size. If the shrink fails, the class tries to recreate the previous view
at its original address. Read `Pointer()` again after a Windows shrink attempt.
If Windows also rejects the recovery mapping, `Pointer()` is null and the
resize reports the recovery error.

For a typed array, compute the element count as `UsedCapacity() / sizeof(T)`
after checking for a whole number of elements. An empty file represents zero
elements. See the [fixture check](../examples/mapped-file-interop/README.md).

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

`DirectMemoryAsArrayMemoryAdapter<T>` views an `IDirectMemory` block as an
array of trivially copyable `T`. Like `where TElement : struct` in C#, the
template is constrained with `requires std::is_trivially_copyable_v<T>`, so
other element types do not compile. It does not own the block, which must
outlive the adapter. `Size()` and `Length()` follow the block's current
`UsedCapacity()`, so trailing bytes of an incomplete element are not counted.
The constructor throws `std::invalid_argument` unless the size at that moment
is a whole number of elements. `Get` and `Set` check the index and copy bytes
with `std::memcpy`. `operator[]` returns a reference into the block and is
invalidated by any reallocation.

`HeapResizableDirectMemory` copies are deep: a copy reserves the same capacity
and copies the used bytes. Moving transfers the block and leaves the source
empty (no block and zero capacities). The source can still be resized.

Like `ObjectName` in C#, the adapter, `FileArrayMemory`,
`HeapResizableDirectMemory`, `FileMappedResizableDirectMemory` and
`TemporaryFileMappedResizableDirectMemory` have an `ObjectName()` member that
describes the object, for example `Heap stored memory block at 0x5600...
address.` The file-backed classes include it in their error messages.

## Static polymorphism

The concepts `CMemory<T>`, `CDirectMemory<T>`, `CResizableDirectMemory<T>` and
`CArrayMemory<T, TElement>` describe the same members as the `I*` interfaces.
Generic code that takes a constrained template parameter calls members without
virtual dispatch. A type can satisfy a concept without deriving from the
matching interface. Every class in this library and every interface satisfies
its concept, so the same template also accepts an interface reference when you
need dynamic dispatch.

```cpp
template <Platform::Memory::CResizableDirectMemory TMemory>
void Grow(TMemory& memory)
{
    memory.ReservedCapacity(memory.ReservedCapacity() * 2);
}
```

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
manual dispatch on a branch. Publication runs on version bumps pushed to `main`
or on a manual run from `main` with **publish** selected.
