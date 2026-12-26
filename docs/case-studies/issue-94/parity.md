# Memory parity review

[Issue #94](https://github.com/linksplatform/Memory/issues/94) originally asked
for analysis. The [December review request](https://github.com/linksplatform/Memory/pull/95#issuecomment-8079107526)
also asks us to implement gaps in C# and C++, report differences to Rust,
and verify code, tests, documentation, diagnostics and CI together.

## Scope and evidence

The [first study](README.md) records requirements R1–R13, proposed libraries,
reproductions, the dependency order and solutions. Its comparison used Rust
0.6.2 and Memory 0.4.1. This pass compares Memory main at
[b082ba6](https://github.com/linksplatform/Memory/commit/b082ba6) plus PR #95
against [platform-mem 0.9.0](https://github.com/linksplatform/mem-rs/tree/0a5b7b2/src).
The submodule and upstream HEAD agreed on 26 December 2026.

1. Check every original ticket, comment, label and blocker against the
   [issue map](issue-map.md). The [completion snapshot](data/completion.tsv)
   records 20 bugs, 24 features and seven tasks, all closed as completed.
   Its last column totals 28 dependency edges. Independent roots require no
   artificial blockers. No open Memory issues remained at review time.
2. Compare observable behavior per backend and reproduce discrepancies in
   both test suites. Include units, ownership, rollback, initialization,
   persistence and synchronization. Preserve byte APIs and opt-in interfaces.
3. Report missing Rust capabilities upstream, then check the release
   fragments, documentation, diagnostics, interoperability, sanitizer and
   platform jobs on the PR commit. The [PR checks](https://github.com/linksplatform/Memory/pull/95/checks)
   record the results of each run.

## Implementation and verification by ticket

Test names refer to the [C# tests](../../../csharp/Platform.Memory.Tests),
[C++ tests](../../../cpp/Platform.Memory.Tests) and
[Rust tests](https://github.com/linksplatform/mem-rs/tree/0a5b7b2/tests).
The [C# guide](../../../csharp/README.md) and [C++ guide](../../../cpp/README.md)
give call examples and lifetime rules.

| Issues | Delivered behavior | Verification |
| --- | --- | --- |
| #11, #48 | Anonymous virtual reservations and fixed heap, mapped and virtual arrays | VirtualResizableDirectMemoryTests, FixedDirectMemoryTests |
| #15, #21, #105 | The original comment led to separate features. Distribute across segment factories and files, queue operations on an owning worker | DistributedTypedMemoryTests, DistributedDirectMemoryTests, AsyncMemoryTests, TranslationParity |
| #16, #49, #67, #99, #120 | Document indexers and rejected capacities, remove broken XML includes and private boilerplate, link guides from the documentation home | Pages build, warning checks, link and comment checks, ResizableDirectMemoryTests |
| #22, #98 | Pin contiguous storage or copy with explicit write-back. Size counts bytes and Length counts whole elements | ArrayMemoryAsDirectMemoryAdapterGeneralTests, ArrayMemoryTests, TranslationParity |
| #42, #75, #89, #90 | Optional C++ interfaces and static concepts, const reads and checked range arithmetic | [Translation audit](../issue-42/PR-82-plan.md), ConceptsTests, ArrayMemoryTests |
| #87, #88, #96, #97, #125 | Round initial capacity without an extra page. Recover a failed remap. Explicit reusable close reports errors and persists used bytes | FileMappedResizableDirectMemoryTests, TranslationParity, mapped fixtures |
| #92, #93, #107, #121 | Matched allocation and release, checked shrink, independent deep copies, configurable alignment | HeapResizableDirectMemoryTests, C++ sanitizer jobs |
| #100, #108 | Checked typed growth, initialized tails, differentiated capacity and allocation errors | RawMemoryTests, MemoryModelTests, TranslationParity |
| #101, mem-rs #50 | Headerless native layout and explicit logical-length close | [Three-language fixtures](../../../examples/mapped-file-interop), platform_memory_fixtures.rs, close_truncated.rs |
| #102, #103, #109, #110 | Range flush, durable sync, sparse file extension, optional logging, interchangeable native and library mappers, read-only views | FileMappingTests, FileMappedMemoryLoggingTests, SparseMappedFileTests, TranslationParity |
| #104, #105 | Scoped reader/writer locks, weak references, ordered async requests and drain before cleanup | SharedMemoryTests, AsyncMemoryTests, TranslationParity |
| #106, #123, mem-rs #48 | Element offsets and synchronized length changes with separate byte and element counts | FileArrayMemoryTests in both languages, file_array.rs |
| #111, #112 | Model-based tests, coverage, persistence example and measured sync/async workloads | [Benchmark scenarios](../../../csharp/Platform.Memory.Benchmarks/README.md), C# coverage and benchmark workflows |
| #113, #114, #116 | Multi-OS PR builds, SHA-pinned actions, local change detection and sanitizers | Workflow trigger tests and C# change detection jobs |
| #115, #117 | Platform.Memory recipe, package-specific release fragments, release automation | [Release process](../../../changelog.d/README.md), changelog validation and native package builds |
| #118, #119 | Release pin automation, locked .NET dependencies without the obsolete mapping package | update-rust-submodule workflow, locked restore and repository audits |
| #122, #124 | Temporary file lifetime and header-only linkage | TemporaryFileMappedResizableDirectMemoryTests, HeaderLinkageTests |
| mem-rs #46, #47, #49 | Explicit stored-data adoption, safe no-op shrink and corrected backend documentation | soundness.rs, persistence.rs, [Rust guide](https://github.com/linksplatform/mem-rs/tree/0a5b7b2#usage) and changelog |

## File-array race

Two writers can both observe length N before either stores element N.
A per-write mutex alone leaves this race intact. Rust fixed it inside
[FileArray::push](https://github.com/linksplatform/mem-rs/blob/0a5b7b2/src/file_array.rs).
In C# and C++, use `Push` to select and fill the slot under one lock.
The regression compares 64 returned positions and values, then shrinks and
regrows the same file. The caller still coordinates independent handles.

C# uses [RandomAccess](https://learn.microsoft.com/dotnet/api/system.io.randomaccess)
for positional I/O. A reader lock allows simultaneous disjoint transfers
while excluding truncation. C++ serializes positioning and transfers.
Path and temporary arrays keep an open descriptor so that a rename cannot
redirect [truncation](https://man7.org/linux/man-pages/man2/ftruncate.2.html)
or sync. A supplied C++23 stream retains its original I/O interface.

## Reverse comparison

A Rust raw view borrows storage and does not grant read-only file access.
Other differences concern stable address ranges, callback storage and
reservation policies. The maintainer requested reports for these upstream
changes. They are separate from the 51 completed original tickets.

- [Read-only and fixed mappings, periodic durability](https://github.com/linksplatform/mem-rs/issues/62)
- [Demand paging and zero-page reclamation](https://github.com/linksplatform/mem-rs/issues/63)
- [Function-backed arrays and snapshot write-back](https://github.com/linksplatform/mem-rs/issues/64)
- [Growth policy, notifications and capacity control](https://github.com/linksplatform/mem-rs/issues/65)
