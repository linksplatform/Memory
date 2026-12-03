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

## File arrays

`FileArrayMemory<T>` opens or creates a binary file of trivially copyable `T`
values in their native representation. `Size()` counts complete elements.
Assigning to `memory[index]` writes at `index * sizeof(T)` and can extend the
file. An index proxy refers to its element for as long as the array is alive.
Reading past the end or encountering a partial element throws
`std::ios_base::failure`. A caller-supplied stream should be opened for binary
read and write with random access. Synchronize concurrent access to the same
instance externally.

## Conan releases

C++ releases starting with 0.2.2 include `platform.memory_<version>.conan.tgz`
alongside the source ZIP. Restore the package with Conan 2 using
`conan cache restore platform.memory_<version>.conan.tgz`. Add
`platform.memory/<version>` to your Conan requirements, install with a C++20
Conan profile, and link the CMake target `Platform.Memory::Platform.Memory`.

The **Deploy new cpp version** workflow can build and test these artifacts via
manual dispatch on a branch. Publication runs on version bumps pushed to `main`
or on a manual run from `main` with **publish** selected.
