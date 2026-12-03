<!-- markdownlint-disable-next-line MD043 -->
# C# mapped files

`FileMappedResizableDirectMemory` stores the native-endian bytes of the values
without a header. See the [shared format](https://github.com/linksplatform/Memory/blob/main/README.md#mapped-file-format).

On open, `UsedCapacity` is the existing length in bytes, and the default
reservation rounds up to the system page size. Set `UsedCapacity` to the
number of initialized bytes before calling `Dispose` or leaving the `using`
block. The file is truncated to that length.

For a typed array, compute the element count as `UsedCapacity / sizeof(T)`
after checking for a whole number of elements. An empty file represents zero
elements. See the [fixture check](https://github.com/linksplatform/Memory/tree/main/examples/mapped-file-interop#readme).
