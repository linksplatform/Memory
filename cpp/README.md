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

The C++ implementation is provided in `cpp/include/FileMappedResizableDirectMemory.hpp`
and `cpp/src/FileMappedResizableDirectMemory.cpp`. It mirrors the behaviour of the
C# version while exposing a simple, exception‑based API.

For a typed array, compute the element count as `UsedCapacity() / sizeof(T)`
after checking for a whole number of elements. An empty file represents zero
elements. See the [fixture check](../examples/mapped-file-interop/README.md).
