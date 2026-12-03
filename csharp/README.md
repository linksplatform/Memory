<!-- markdownlint-disable-next-line MD043 -->
# C# mapped files

`FileMappedResizableDirectMemory` stores the native-endian bytes of the values
without a header. See the [shared format](https://github.com/linksplatform/Memory/blob/main/README.md#mapped-file-format).

On open, `UsedCapacity` is the existing length in bytes. The initial
reservation is the smallest whole number of system pages that fits the
existing file and the requested minimum, with at least one page reserved.
Set `UsedCapacity` to the number of initialized bytes before calling
`Dispose` or leaving the `using` block. The file is truncated to that length.

If setting `ReservedCapacity` throws, for example because the file system
cannot hold the requested length, the capacity, the file length, and the
mapping stay as they were. On Windows, read `Pointer` again after a failed
truncation, because the restored view can have a different address.

For a typed array, compute the element count as `UsedCapacity / sizeof(T)`
after checking for a whole number of elements. An empty file represents zero
elements. See the [fixture check](https://github.com/linksplatform/Memory/tree/main/examples/mapped-file-interop#readme).

## Array memory

`IArrayMemory<T>.Length` counts complete elements and is the bound for
indexed reads. `IMemory.Size` reports the number of bytes, including any
trailing bytes in a file or direct-memory block. `ArrayMemory<T>` takes the
element count as its constructor argument.

Reading a negative index or an index at or beyond `Length` throws
`ArgumentOutOfRangeException`. Writing to `FileArrayMemory<T>` at or beyond
`Length` extends the file to hold the new element.

See the [C# changelog](CHANGELOG.md) for migration guidance.
