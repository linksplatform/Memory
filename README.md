[![C# NuGet version](https://img.shields.io/nuget/v/Platform.Memory?label=C%23%20NuGet)](https://www.nuget.org/packages/Platform.Memory)
[![C++ NuGet version](https://img.shields.io/nuget/v/Platform.Memory.TemplateLibrary?label=C%2B%2B%20NuGet)](https://www.nuget.org/packages/Platform.Memory.TemplateLibrary)
[![C# build](https://github.com/linksplatform/Memory/actions/workflows/csharp.yml/badge.svg)](https://github.com/linksplatform/Memory/actions/workflows/csharp.yml)
[![C++ build](https://github.com/linksplatform/Memory/actions/workflows/deploy-cpp.yml/badge.svg)](https://github.com/linksplatform/Memory/actions/workflows/deploy-cpp.yml)
[![Codacy Badge](https://api.codacy.com/project/badge/Grade/b50408b8bf1443c6900c4253449d9568)](https://app.codacy.com/gh/linksplatform/Memory?utm_source=github.com&utm_medium=referral&utm_content=linksplatform/Memory&utm_campaign=Badge_Grade_Settings)
![CodeFactor](https://www.codefactor.io/repository/github/linksplatform/memory/badge)

# [Memory](https://github.com/linksplatform/Memory)

Platform.Memory provides byte storage, typed views and indexed arrays in C#,
C++ and Rust. Start at the [documentation home](https://linksplatform.github.io/Memory/)
or choose a language below. The guides describe the current source tree.
Check the [changelog](CHANGELOG.md) for released features and the
[fragment guide](changelog.d/README.md) when contributing a package change.

| Language | Get started | Reference |
| --- | --- | --- |
| C# | [NuGet](https://www.nuget.org/packages/Platform.Memory) · [Guide](csharp/README.md) | [API by type](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.html) · [Source PDF](https://linksplatform.github.io/Memory/csharp/Platform.Memory.pdf) |
| C++23 | [Native NuGet package](https://www.nuget.org/packages/Platform.Memory.TemplateLibrary) · [Conan](cpp/README.md#conan-releases) · [Guide](cpp/README.md) | [API by header](https://linksplatform.github.io/Memory/cpp/files.html) · [Public headers](cpp/Platform.Memory) |
| Rust | [platform-mem](https://crates.io/crates/platform-mem) · [Guide](https://github.com/linksplatform/mem-rs#readme) | [Pinned API](https://linksplatform.github.io/Memory/rust/platform_mem/) · [Released API](https://docs.rs/platform-mem/) · [Pinned source](rust) |

## Choose a memory type

The type links below open the C# API. In C# and C++,
[`IMemory`](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.IMemory.html)
reports size in bytes. Use
[`IDirectMemory`](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.IDirectMemory.html)
for a pointer or
[`IArrayMemory<T>`](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.IArrayMemory-1.html)
for element indices. C++ also supports
[compile-time interfaces](cpp/README.md#static-polymorphism).

| Task or type | C# | C++ |
| --- | --- | --- |
| [`HeapResizableDirectMemory`](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.HeapResizableDirectMemory.html) | [Initialization](csharp/README.md#heap-memory-initialization) | [Alignment](cpp/README.md#heap-alignment-and-capacity-errors) |
| `VirtualResizableDirectMemory`, `VirtualArrayMemory<T>` | [Anonymous pages](csharp/README.md#anonymous-virtual-memory) | [Anonymous pages](cpp/README.md#anonymous-virtual-memory) |
| [Demand-paged memory](docs/automatic-memory-growth.md) | [Checked ranges](csharp/README.md#demand-paged-memory) | [Checked ranges](cpp/README.md#demand-paged-memory) |
| `HeapFixedDirectMemory`, `FileMappedFixedDirectMemory` | [Fixed allocations](csharp/README.md#fixed-allocations) | [Fixed allocations](cpp/README.md#fixed-allocations) |
| [`FileMappedResizableDirectMemory`](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.FileMappedResizableDirectMemory.html), [`TemporaryFileMappedResizableDirectMemory`](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.TemporaryFileMappedResizableDirectMemory.html) | [Mapped files](csharp/README.md#mapped-files) | [Mapped files](cpp/README.md#mapped-files) |
| Read an existing file without changing it | [Read-only views](csharp/README.md#read-only-mappings) · [Mappers](csharp/README.md#mapping-backends) | [Backends and views](cpp/README.md#mapping-backends-and-read-only-views) |
| [`ArrayMemory<T>`](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.ArrayMemory-1.html), [`FileArrayMemory<T>`](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.FileArrayMemory-1.html) | [Arrays and bulk I/O](csharp/README.md#array-memory) | [Arrays](cpp/README.md#array-memories) · [Files](cpp/README.md#file-arrays) |
| Compute values on demand with `FunctionArrayMemory<T>` | [Sequences and replay](examples/function-memory/Program.cs) | [Sparse pixels and discarded writes](examples/function-memory/main.cpp) |
| Convert between arrays and pointers | [Adapters](csharp/README.md#direct-access-to-array-memory) | [Adapters](cpp/README.md#direct-access-to-array-memory) |
| Spread an array across drives or file shares | [Distributed memory](csharp/README.md#distributed-direct-memory) | [Distributed memory](cpp/README.md#distributed-direct-memory) |
| Initialize elements and take slices | [Typed storage](csharp/README.md#typed-resizable-memory) | [Typed storage](cpp/README.md#typed-resizable-memory) |
| Manage capacity and handle failures | [Reservation](csharp/README.md#size-and-reservation) · [Errors](csharp/README.md#capacity-errors) | [Reservation](cpp/README.md#size-and-reservation) · [Errors](cpp/README.md#heap-alignment-and-capacity-errors) |
| Track reallocations | [Events](csharp/README.md#reservation-events) | [Callbacks](cpp/README.md#reservation-callbacks) |
| Synchronize readers and writers | [Shared memory](csharp/README.md#shared-memory) | [Shared memory](cpp/README.md#shared-memory) |
| Queue work on an I/O thread | [Async operations](csharp/README.md#asynchronous-memory) | [Futures](cpp/README.md#asynchronous-memory) |
| Flush, sync and log file operations | [Durability](csharp/README.md#mapped-file-durability) · [Diagnostics](csharp/README.md#mapped-file-diagnostics) | [Durability and diagnostics](cpp/README.md#durability-and-diagnostics) |

See [non-persistent and append-only memory](docs/non-persistent-and-log-memory.md)
for scratch storage, function-backed views, discarded writes and journal replay.

Try the [C# persistence example](examples/mapped-file-persistence/)
or the [C++ typed and shared memory example](examples/cpp-typed-memory/).

## Rust

See the [cross-language comparison](docs/case-studies/issue-94/parity.md)
for equivalent operations and differences between the three APIs.

The Rust implementation lives in [mem-rs](https://github.com/linksplatform/mem-rs)
and is published on crates.io as [`platform-mem`](https://crates.io/crates/platform-mem).
See the [backend table](https://github.com/linksplatform/mem-rs#backends)
for allocator-backed, inline, borrowed, virtual, mapped, positional and
segmented storage. Use `Shared` and `WeakShared` for synchronized access.
Enable the `async` feature for `AsyncMem` and `AsyncFileMem`. The default
mapping backend is `memmap2`. Disable default features for native mappings
or select `mmap-rs` as described in the [installation guide](https://github.com/linksplatform/mem-rs#installation).

To check out the version used by this repository, run
`git submodule update --init rust`.
The current pin is `v0.10.0`. The [Rust submodule workflow](.github/workflows/update-rust-submodule.yml)
checks for new upstream releases weekly and opens a pull request for updates.
If GitHub holds the checks for approval, the updater fails with instructions.
Review the generated PR, select **Approve workflows to run**, and check the
Rust and interoperability results before merging. For unattended validation,
install a GitHub App on this repository with write access to Contents and
Pull requests. Set the Actions variable `RUST_UPDATE_APP_CLIENT_ID` and the
secret `RUST_UPDATE_APP_PRIVATE_KEY`. The updater checks that both workflows
registered for the proposed commit. The PR shows their final results.

## Anonymous virtual memory

C# and C++ provide `VirtualResizableDirectMemory` for growable byte storage
and `VirtualArrayMemory<T>` for fixed-capacity element storage on Windows,
Linux, and macOS. Their Rust counterparts are `VirtualMem` and `VirtualArray`.
Both types use anonymous system pages. A new growable block maps pages on
its first reservation. Growth commits zero-filled pages, and
`ShrinkToFit` releases whole spare pages while keeping the used bytes
accessible. Shrinking to zero and calling `ShrinkToFit` releases the whole
mapping.

The pointer stays stable while growth fits the current address range.
Pass an explicit maximum reservation to keep the address stable up to
that limit. With the default automatic range, growth beyond the range
can relocate the block. The C# and C++ reservation notifications report
the new pointer when the address changes.

In C#, use `AsRawMemory<T>()` for initialized growth and
`IVirtualMemoryMapper` to supply a mapping backend.

```csharp
const int maxBytes = 65536, count = 16;
using var memory = new VirtualResizableDirectMemory(0, maxBytes);
memory.AsRawMemory<uint>().GrowFilled(3, 7);
using var array = new VirtualArrayMemory<uint>(count);
```

In C++, initialize the used bytes through `Pointer()` after `Resize()`.
`MappedVirtualResizableDirectMemory` and `MappedVirtualArrayMemory` accept
a custom reservation type.

```cpp
using namespace Platform::Memory;
constexpr std::size_t maxBytes = 65536, count = 16;
VirtualResizableDirectMemory memory{0, maxBytes};
VirtualArrayMemory<std::uint32_t> array{count};
```

Pass the capacity and an initial length of zero to start with an empty array.
Use `Resize(length, fill)` to change the used length up to its fixed capacity.

## Mapped file format

C# `FileMappedResizableDirectMemory`, C++ `FileMappedResizableDirectMemory`, and
Rust `FileMapped<T>` share this format. The file contains the contiguous
native-endian bytes of the values, with no header or sidecar. Use the same
element size, representation, and endianness in each implementation. For
example, use C# `ulong`, C++ `std::uint64_t`, and Rust `u64`.

On open, the file length is the stored byte length. For a typed reader, the
element count is that length divided by `sizeof(T)` and the length must be a
multiple of `sizeof(T)`. C# and C++ accept any byte length and report it
through `Size` and `Size()` respectively. Check the length before
treating a pointer as a typed array. Rust `FileMapped::open` and `adopt_stored` log a warning
and ignore incomplete trailing elements. Validate the byte length before
opening a typed mapping to avoid losing a partial element on truncation. A byte-oriented reader can access all bytes.

The default working file reservation is page-rounded. C# and C++ permit
explicit byte-sized reservations. C# `Dispose` and C++ `Close` or destruction
trim the file to the last stored byte. In the Rust submodule,
`FileMapped::open` adopts a file's contents and `FileMapped::from_path`
starts with an empty logical slice. Use `close_truncated()` after adopting
or writing all desired elements to flush and trim to the logical length.
Ordinary Rust `close()` and drop preserve the reservation.

Give the active writer exclusive control of the file and release separate
mappings before closing. Read or exchange files after closing the writer. A
headerless file created by an older implementation may already include page
padding. Every complete element in that file counts as data, including zero
values. Recovering the original logical length requires information from the
application that wrote it.

The [fixture check](examples/mapped-file-interop/README.md) exercises every
writer and reader combination.

## Benchmarks

See the [C# benchmark guide](csharp/Platform.Memory.Benchmarks/README.md) to
run BenchmarkDotNet locally or on demand in GitHub Actions.

## C# dependencies

Target [.NET 10][dotnet-10] or [.NET 11][dotnet-11]. The
[project](csharp/Platform.Memory/Platform.Memory.csproj) references
[Platform.IO](https://github.com/linksplatform/IO),
[Platform.Unsafe](https://www.nuget.org/packages/Platform.Unsafe) and
[Microsoft.Extensions.Logging.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions).

Originally forked from [Konard/LinksPlatform](https://github.com/Konard/LinksPlatform/tree/1af617ce19994e78e7ed5c980075c18f8f6cf7f9/Platform/Platform.Memory).

## Dependent libraries
*   [Platform.Data.Doublets](https://github.com/linksplatform/Data.Doublets)

[dotnet-10]: https://dotnet.microsoft.com/download/dotnet/10.0
[dotnet-11]: https://dotnet.microsoft.com/download/dotnet/11.0
