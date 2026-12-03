<!-- markdownlint-disable-next-line MD043 -->
# C++ mapped files

`FileMappedResizableDirectMemory` stores the native-endian bytes of the values
without a header. See the [shared format](../README.md#mapped-file-format).

On open, `UsedCapacity()` is the existing length in bytes, and the default
reservation rounds up to the system page size. Set `UsedCapacity(bytes)` to
the number of initialized bytes before closing. `Close()` flushes and unmaps
the view before truncating to that length. Closing again is harmless, and the
destructor attempts the same operation when the owner leaves scope. Call
`Close()` explicitly to handle errors.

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

## Conan package

Download `platform.memory_<version>.conan.tgz` from the corresponding C++
release and restore it with Conan 2. Use the version from the archive filename.
[C++ releases](https://github.com/linksplatform/Memory/releases)

```sh
conan cache restore platform.memory_0.2.2.conan.tgz
```

The source ZIP also includes the recipe. To create the package from source,
extract the ZIP and use a C++20 Conan profile.

```sh
conan create Platform.Memory --version 0.2.2 -s compiler.cppstd=20 --build=missing
```

Add `platform.memory/<version>` to your Conan requirements and link the
`Platform.Memory::Platform.Memory` CMake target. The recipe declares GSL and
mio as public dependencies.
