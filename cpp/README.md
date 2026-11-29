# C++ mapped files

[`FileMappedResizableDirectMemory`](Platform.Memory/FileMappedResizableDirectMemory.h) uses the [shared mapped file format](../README.md#mapped-file-format). The file contains the native-endian bytes of the values without a header. On open, `UsedCapacity()` is the existing length in bytes, and the default reservation rounds up to the system page size. Set `UsedCapacity(bytes)` to the number of initialized bytes before closing. `Close()` flushes and unmaps the view before truncating to that length. Closing again is harmless, and the destructor attempts the same operation when the owner leaves scope. Call `Close()` explicitly to handle errors.

For a typed array, compute the element count as `UsedCapacity() / sizeof(T)` after checking for a whole number of elements. An empty file represents zero elements. For interoperability coverage, see the [fixture check](../examples/mapped-file-interop/README.md).
