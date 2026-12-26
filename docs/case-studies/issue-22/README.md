# Converting array memory to direct memory

[Issue 22](https://github.com/linksplatform/Memory/issues/22) asks for a
conversion. Its two comments suggest a permanent pin and .NET Memory.
[PR 83](https://github.com/linksplatform/Memory/pull/83) asks for working
behavior consistent with [the parity plan](https://github.com/linksplatform/Memory/issues/94).
The [parent study](https://github.com/linksplatform/Memory/blob/issue-94-546989791777/docs/case-studies/issue-94/README.md)
identifies slice and pointer access and the size prerequisite in #98.

## Storage and lifetime

[RawMem::raw_view](https://github.com/linksplatform/mem-rs/blob/main/src/raw_mem.rs)
covers initialized elements and requires the caller to respect the borrow.
Here the equivalent extent is Length times the element width. A five-byte
file of four-byte integers has one complete element. Exposing five integers
would read beyond the file, and writing them back would extend it.

A managed array can move during collection. The live adapter uses
[Memory.Pin](https://learn.microsoft.com/dotnet/api/system.memory-1.pin)
on the actual array and releases its handle on disposal, with finalization
as a fallback. This avoids reflection and limits the pin to the borrow.
C++ can borrow the address of the first vector element directly.

An indexer alone cannot guarantee an address, especially for file storage.
A snapshot costs linear time and memory but provides a stable buffer even
for such sources. Its contents are authoritative until synchronization.
Refreshing on each pointer read lost pending edits in the original draft.
Write-back requires exclusive access and can fail partway through.
C++ makes the operation explicit to keep its destructor safe. C# also
synchronizes on deterministic disposal, never during finalization.

## Verification

| Requirement | Regression coverage |
| --- | --- |
| Stable live address and shared writes | C# pointer stability and write access tests, C++ SharesStorageThroughDirectInterface |
| Correct byte extent, including empty arrays and partial files | EmptyViewsHaveNoAddress, FileWriteBackPreservesPartialElement, C++ empty view assertions |
| Pending writes, read-only snapshots and synchronization | ReadWriteModeTest, ReadOnlyModeTest, SyncOnDisposeTest, C++ SnapshotSupportsInterfacesAndStaticDispatch |
| Prevent stale pointer retrieval and resized write-back | DisposalTest, ChangedLengthRejectsWriteBackAndReleasesView, C++ changed-length assertion |
