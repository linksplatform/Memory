<!-- markdownlint-disable-next-line MD043 -->
# C# mapped files

`FileMappedResizableDirectMemory` stores the native-endian bytes of the values
without a header. See the [shared format](https://github.com/linksplatform/Memory/blob/main/README.md#mapped-file-format).

On open, `UsedCapacity` is the existing length in bytes. The initial
reservation is the smallest whole number of system pages that fits the
existing file and the requested minimum, with at least one page reserved.
Set `UsedCapacity` to the number of initialized bytes before calling
`Dispose` or leaving the `using` block. The file is truncated to that length.

Newly reserved space reads as zero. On file systems that support sparse files,
such as NTFS, the file can grow without allocating disk space for untouched
regions.

If setting `ReservedCapacity` throws, for example because the file system
cannot hold the requested length, the capacity, the file length, and the
mapping stay as they were. On Windows, read `Pointer` again after a failed
truncation, because the restored view can have a different address.
`PointerChanged` reports that address before the exception propagates.

For a typed array, compute the element count as `UsedCapacity / sizeof(T)`
after checking for a whole number of elements. An empty file represents zero
elements. See the [fixture check](https://github.com/linksplatform/Memory/tree/main/examples/mapped-file-interop#readme).

## Heap memory initialization

`HeapResizableDirectMemory` clears the initial reservation and newly reserved
bytes when the reservation grows. For a caller that overwrites these bytes,
pass `zeroInitialize: false` to skip clearing.

```csharp
using var memory = new HeapResizableDirectMemory(4096, zeroInitialize: false);
```

With clearing disabled, new bytes may contain stale data from a previous
allocation or uninitialized values. Write each byte before reading, copying,
or exposing it. Changing `UsedCapacity` only updates the byte count.

## Reservation growth

Heap, file-mapped, and temporary-file memories have a positive byte
`GrowthStep`. Set it to `ResizableDirectMemoryBase.MinimumCapacity` for
page-sized increments. The default step of one byte gives exact growth.
Each growth adds the smallest whole number of steps to the current
reservation that meets the request. Initial reservations and explicit
shrinks follow their usual rules.

```csharp
using var memory = new HeapResizableDirectMemory { GrowthStep = 1024 };
memory.Reserve(memory.ReservedCapacity + 1); // Adds one 1024-byte step.
```

`Reserve(additional)` is an extension on `IResizableDirectMemory`. It
resizes only when the existing spare capacity is insufficient and leaves
`UsedCapacity` alone. After any resize, read `Pointer` again before accessing
the storage. Setting `UsedCapacity` still requires enough reserved space.

## Capacity errors

| Exception | When it occurs |
| --- | --- |
| `CapacityOverflowException` | The byte count or rounded reservation exceeds an arithmetic, native, or backing-file limit. |
| `OverGrowException` | Setting `UsedCapacity` would exceed the reservation. `ToGrow` is the requested increase and `Available` is the spare capacity, both in bytes. |
| `CapacityBelowUsedException` | A nonnegative reservation would discard used bytes. `RequestedCapacity` and `UsedCapacity` give the two byte counts. |
| `AllocationException` | A heap or backing-file operation fails with an `OutOfMemoryException` or `IOException`. `InnerException` exposes the original failure. |

The capacity exceptions derive from `ArgumentOutOfRangeException`.
Negative capacity assignments also throw `ArgumentOutOfRangeException`.
`AllocationException` derives from `IOException` and preserves the error
code of an underlying `IOException`.

Use `TryGrow(additional)` when the bytes have already been written into the
reservation. It returns `false` when they exceed the available space. On
success it updates the used byte count. Initialize the bytes before reading
or exposing them.

## Reservation events

`IResizableDirectMemory.PointerChanged` lets callers refresh cached
addresses when a successful change to `ReservedCapacity` moves the block.
`CapacityChanged` reports every successful change to the reservation in
bytes. Both events carry the old and new values and run synchronously after
the resize commits. The pointer event runs first when the address changes.
Treat the old address only as a value for comparison. Handler exceptions
propagate after the resize has committed. If a failed resize still moves the
block, `PointerChanged` runs before the resize exception propagates and
`CapacityChanged` does not run. If that handler throws, an
`AggregateException` contains the resize exception and then the handler
exception.

```csharp
using IResizableDirectMemory memory = new HeapResizableDirectMemory();
var cached = memory.Pointer;
memory.PointerChanged += (_, current) => cached = current;
memory.ReservedCapacity = 0;
```

## Array memory

`IArrayMemory<T>.Length` counts complete elements and is the bound for
indexed reads. `IMemory.Size` reports the number of bytes, including any
trailing bytes in a file or direct-memory block. `ArrayMemory<T>` takes the
element count as its constructor argument.

Reading a negative index or an index at or beyond `Length` throws
`ArgumentOutOfRangeException`. Writing to `FileArrayMemory<T>` at or beyond
`Length` extends the file to hold the new element.

See the [C# changelog](CHANGELOG.md) for migration guidance.
