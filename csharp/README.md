# C# mapped files

[`FileMappedResizableDirectMemory`](Platform.Memory/FileMappedResizableDirectMemory.cs) uses the [shared mapped file format](../README.md#mapped-file-format). The file contains the native-endian bytes of the values without a header. On open, `UsedCapacity` is the existing length in bytes, and the default reservation rounds up to the system page size. Set `UsedCapacity` to the number of initialized bytes before calling `Dispose` or leaving the `using` block. The file is truncated to that length.

For a typed array, compute the element count as `UsedCapacity / sizeof(T)` after checking for a whole number of elements. An empty file represents zero elements. For interoperability coverage, see the [fixture check](../examples/mapped-file-interop/README.md).
