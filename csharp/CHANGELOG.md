<!-- markdownlint-disable-next-line MD043 -->
# C# changelog

## 0.5.2

- Shrinking a `HeapResizableDirectMemory` reservation to or above
  `UsedCapacity` preserves the retained bytes. Growing the reservation clears
  only the newly reserved bytes.

## 0.5.1

- Document when the `ReservedCapacity` and `UsedCapacity` setters throw
  `ArgumentOutOfRangeException`.
- Clarify initial heap and mapped-file reservations, backing storage disposal,
  and index bounds for writes to direct memory through the array adapter.

## 0.5.0

- `IArrayMemory<T>.Length` reports the number of complete elements for
  `ArrayMemory<T>`, `FileArrayMemory<T>`, and
  `DirectMemoryAsArrayMemoryAdapter<T>`. Custom `IArrayMemory<T>` implementations
  must implement `Length`.
- `IMemory.Size` reports bytes for all three implementations.
  `ArrayMemory<T>.Size` now reports the byte size of the element storage.
  Use `Length` in index bounds and loops. The `ArrayMemory<T>` constructor
  takes an element count.
- Indexed reads outside `0 <= index < Length` throw
  `ArgumentOutOfRangeException`. Check `Length` before reading if your code
  previously relied on the zero or default value returned by `FileArrayMemory<T>`
  past the end of the file.
