[![C# NuGet version](https://img.shields.io/nuget/v/Platform.Memory?label=C%23%20NuGet)](https://www.nuget.org/packages/Platform.Memory)
[![C++ NuGet version](https://img.shields.io/nuget/v/Platform.Memory.TemplateLibrary?label=C%2B%2B%20NuGet)](https://www.nuget.org/packages/Platform.Memory.TemplateLibrary)
[![C# build](https://github.com/linksplatform/Memory/actions/workflows/csharp.yml/badge.svg)](https://github.com/linksplatform/Memory/actions/workflows/csharp.yml)
[![C++ build](https://github.com/linksplatform/Memory/actions/workflows/deploy-cpp.yml/badge.svg)](https://github.com/linksplatform/Memory/actions/workflows/deploy-cpp.yml)
[![Codacy Badge](https://api.codacy.com/project/badge/Grade/b50408b8bf1443c6900c4253449d9568)](https://app.codacy.com/gh/linksplatform/Memory?utm_source=github.com&utm_medium=referral&utm_content=linksplatform/Memory&utm_campaign=Badge_Grade_Settings)
[![CodeFactor](https://www.codefactor.io/repository/github/linksplatform/memory/badge)](https://www.codefactor.io/repository/github/linksplatform/memory)

# [Memory](https://github.com/linksplatform/Memory)

LinksPlatform's Platform.Memory Class Library contains classes for memory management simplification. Here you can find multiple implementations of [IMemory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.IMemory.html) interface.

The data can be accessed using [the raw pointer](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.IDirectMemory.html) or [by element's index](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.IArrayMemory-1.html) and can be stored in volatile memory:
* [HeapResizableDirect](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.HeapResizableDirectMemory.html),
* [VirtualResizableDirectMemory and VirtualArrayMemory](#anonymous-virtual-memory),
* [ArrayMemory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.ArrayMemory-1.html)

or in non-volatile memory:
* [FileMappedResizableDirectMemory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.FileMappedResizableDirectMemory.html),
* [TemporaryFileMappedResizableDirectMemory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.TemporaryFileMappedResizableDirectMemory.html),
* [FileArrayMemory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.FileArrayMemory-1.html).

Namespace: [Platform.Memory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.html)

Use [`AsyncMemory<T>`](csharp/README.md#asynchronous-memory) for typed allocation,
access, resizing, and flushing on a dedicated I/O thread, with asynchronous disposal.

Forked from: [Konard/LinksPlatform/Platform/Platform.Memory](https://github.com/Konard/LinksPlatform/tree/1af617ce19994e78e7ed5c980075c18f8f6cf7f9/Platform/Platform.Memory)

NuGet package: [Platform.Memory](https://www.nuget.org/packages/Platform.Memory)

See the [changelog](CHANGELOG.md) for recent C# and C++ releases and the
[fragment guide](changelog.d/README.md) when contributing a package change.

## Rust

The Rust implementation lives in [mem-rs](https://github.com/linksplatform/mem-rs)
and is published on crates.io as [`platform-mem`](https://crates.io/crates/platform-mem).
To check out the version used by this repository, run
`git submodule update --init rust`.
The current pin includes the exact-length mapped-file exchange API added after
`v0.8.0`. The [Rust submodule workflow](.github/workflows/update-rust-submodule.yml)
checks for new upstream releases weekly and opens a pull request for updates.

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
using var memory = new VirtualResizableDirectMemory(0, maxBytes);
memory.AsRawMemory<uint>().GrowFilled(3, 7);
using var array = new VirtualArrayMemory<uint>(count);
```

In C++, initialize the used bytes through `Pointer()` after `Resize()`.
`MappedVirtualResizableDirectMemory` and `MappedVirtualArrayMemory` accept
a custom reservation type.

```cpp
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
multiple of `sizeof(T)`. C# and C++ expose `UsedCapacity` in bytes and can open
any byte length. If you interpret their pointers as a typed array, check the
length before doing so. Rust `FileMapped::open_for_exchange` and
`adopt_stored` on an exchange mapping return an invalid-data error for an
incomplete element. A byte-oriented reader can access all bytes.

The default working file reservation is page-rounded. C# and C++ permit
explicit byte-sized reservations. C# `Dispose` and C++ `Close` or destruction
trim the file to the last stored byte. In the Rust submodule,
`FileMapped::open_for_exchange` adopts a file's contents and
`FileMapped::from_path_for_exchange` starts with an empty logical slice.
Both trim the reservation on close or drop and preserve stored bytes that
the caller has yet to adopt. Use explicit close in C++ or Rust to handle
I/O errors.

Give the active writer exclusive control of the file and release separate
mappings before closing. Read or exchange files after closing the writer. A
headerless file created by an older implementation may already include page
padding. Every complete element in that file counts as data, including zero
values. Recovering the original logical length requires information from the
application that wrote it.

See the implementation notes for [C#](csharp/README.md), [C++](cpp/README.md),
and [Rust](rust).
The C++ API includes typed initialized growth, scoped shared-memory callbacks,
queued asynchronous operations, aligned heap storage, pluggable read-only
mappings, and durability controls. See the [C++ guide](cpp/README.md) and
[runnable example](examples/cpp-typed-memory).
The [fixture check](examples/mapped-file-interop/README.md) exercises every
writer and reader combination.

## Benchmarks

See the [C# benchmark guide](csharp/Platform.Memory.Benchmarks/README.md) to
run BenchmarkDotNet locally or on demand in GitHub Actions.

## [Documentation](https://linksplatform.github.io/Memory/csharp)
[PDF file](https://linksplatform.github.io/Memory/csharp/Platform.Memory.pdf) with code for e-readers.

## Depend on

* [.NET 10][dotnet-10] and [.NET 11][dotnet-11] provide the memory-mapping APIs.
* [Platform.IO](https://github.com/linksplatform/IO)

## Dependent libraries
*   [Platform.Data.Doublets](https://github.com/linksplatform/Data.Doublets)

[dotnet-10]: https://dotnet.microsoft.com/download/dotnet/10.0
[dotnet-11]: https://dotnet.microsoft.com/download/dotnet/11.0
