<!-- markdownlint-disable-next-line MD043 -->
# Changelog

The C# and C++ packages have independent versions.

<!-- releases -->

## C# 0.19.0 (2026-12-27)

- Add `SharedMemory<T>` for thread-safe access to typed resizable memory. Read and write callbacks keep spans inside a reader/writer lock, and all growth, shrinking, and reservation operations use the write lock.
- Add `AsyncMemory<T>` with asynchronous allocation, typed reads and writes, initialized growth, resizing, reservation, flushing, and disposal through a channel and a dedicated I/O thread. Add synchronous versus asynchronous BenchmarkDotNet comparisons.
- Add anonymous virtual memory through `VirtualResizableDirectMemory` and `VirtualArrayMemory<T>` on Windows, Linux, and macOS. A fixed address range keeps the pointer stable while whole pages commit or decommit on resize.
- Add `DemandPagedMemory` for checked access to a stable, zero-initialized virtual memory region that supplies backing pages as needed. Add `DynamicMemory` for scoped access with automatic zero-page reclamation and optional file persistence.
- Add `FunctionArrayMemory<T>` for on-demand reads and optional writes without allocating storage for every element.
- Add typed segmented memory with per-segment allocation, cross-segment access, and persistent file placement across drives or writable file shares.
- Expose unmanaged array elements through IDirectMemory with a live pinned ArrayMemory view or a writable or read-only snapshot of any IArrayMemory.
- Add fixed heap and file-mapped memory with bounded typed views and stable addresses.
- Add atomic append, element-based resizing, bulk snapshots and disk sync to file arrays. Support exact typed reservations, factory and zeroed resizing, and sparse mapped zero growth. Add nonblocking shared callbacks and worker callbacks, queued sync, zero growth and shrink operations. Allow fixed typed growth over borrowed buffer slices. Support caller-selected heap allocators.
- Automate C# package versioning, changelog updates, and publishing from changelog fragments.
- Document the distributed array index bounds and verify the rendered C# API against the compiler XML for both target frameworks.
- Refresh the .NET toolchain and align the locked logging dependencies across the library, tests and examples.
- Validate release metadata and distinguish protected branch failures from concurrent version updates.
- Update the documentation parser and shared diagnostic dependencies and lock example and probe restores.
- Check publication settings before staging a new C# release on protected main.
- Verify release credentials and public package downloads before reporting a successful C# release.
- Add getting started and virtual memory examples to the package guide and fix links to repository documentation.

## Earlier releases

See the [C# changelog](csharp/CHANGELOG.md) and the
[GitHub release archive](https://github.com/linksplatform/Memory/releases).
