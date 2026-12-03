[![NuGet Version and Downloads count](https://img.shields.io/nuget/v/Platform.Memory?label=nuget&style=flat)](https://www.nuget.org/packages/Platform.Memory)
[![Actions Status](https://github.com/linksplatform/Memory/workflows/CD/badge.svg)](https://github.com/linksplatform/Memory/actions?workflow=CD)
[![Codacy Badge](https://api.codacy.com/project/badge/Grade/b50408b8bf1443c6900c4253449d9568)](https://app.codacy.com/gh/linksplatform/Memory?utm_source=github.com&utm_medium=referral&utm_content=linksplatform/Memory&utm_campaign=Badge_Grade_Settings)
[![CodeFactor](https://www.codefactor.io/repository/github/linksplatform/memory/badge)](https://www.codefactor.io/repository/github/linksplatform/memory)

# [Memory](https://github.com/linksplatform/Memory)

LinksPlatform's Platform.Memory Class Library contains classes for memory management simplification. Here you can find multiple implementations of [IMemory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.IMemory.html) interface.

The data can be accessed using [the raw pointer](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.IDirectMemory.html) or [by element's index](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.IArrayMemory-1.html) and can be stored in volatile memory:
* [HeapResizableDirect](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.HeapResizableDirectMemory.html),
* [ArrayMemory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.ArrayMemory-1.html)

or in non-volatile memory:
* [FileMappedResizableDirectMemory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.FileMappedResizableDirectMemory.html),
* [TemporaryFileMappedResizableDirectMemory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.TemporaryFileMappedResizableDirectMemory.html),
* [FileArrayMemory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.FileArrayMemory-1.html).

Namespace: [Platform.Memory](https://linksplatform.github.io/Memory/csharp/api/Platform.Memory.html)

Forked from: [Konard/LinksPlatform/Platform/Platform.Memory](https://github.com/Konard/LinksPlatform/tree/1af617ce19994e78e7ed5c980075c18f8f6cf7f9/Platform/Platform.Memory)

NuGet package: [Platform.Memory](https://www.nuget.org/packages/Platform.Memory)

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
length before doing so. Rust `open` and `adopt_stored` return an invalid-data
error for an incomplete element. A byte-oriented reader can access all bytes.

The default working file reservation is page-rounded. C# and C++ permit
explicit byte-sized reservations. C# `Dispose` and C++ `Close` or destruction
trim the file to the last stored byte. With Rust `FileMapped<T>` 0.8, call
`remap(used_byte_length, used_byte_length)` before `close` or `Drop` to trim
the file for exchange. Its `close` preserves the current file length. Rust's
lower-level `from_path` and `new` preserve existing stored bytes when the
caller adopts a prefix. Use explicit close in C++ or Rust to handle I/O errors.

Give the active writer exclusive control of the file and release separate
mappings before closing. Read or exchange files after closing the writer. A
headerless file created by an older implementation may already include page
padding. Every complete element in that file counts as data, including zero
values. Recovering the original logical length requires information from the
application that wrote it.

See the implementation notes for [C#](csharp/README.md), [C++](cpp/README.md),
and Rust in the [`rust` submodule](rust). The Rust implementation is published
separately as [`platform-mem`](https://crates.io/crates/platform-mem).
The [fixture check](examples/mapped-file-interop/README.md) exercises every
writer and reader combination.

## [Documentation](https://linksplatform.github.io/Memory/csharp)
[PDF file](https://linksplatform.github.io/Memory/csharp/Platform.Memory.pdf) with code for e-readers.

## Depend on
*   [.NET 11][dotnet-11] provides the memory-mapping APIs.

[dotnet-11]: https://dotnet.microsoft.com/download/dotnet/11.0
*   [Platform.IO](https://github.com/linksplatform/IO)

## Dependent libraries
*   [Platform.Data.Doublets](https://github.com/linksplatform/Data.Doublets)
