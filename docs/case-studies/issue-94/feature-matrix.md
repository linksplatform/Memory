# Feature matrix: C# vs C++ vs mem-rs

> **Historical snapshot from November 2026.** See the [current parity review](parity.md)
> for the delivered APIs, regression tests and remaining upstream differences.
> Probe links point to the original checkout. The old probes deliberately exercise
> failing versions and are unsuitable for current release validation.

Versions compared: Memory `main` [`bf31e5d`](https://github.com/linksplatform/Memory/commit/bf31e5d) (C# 0.4.1, C++ translation) and mem-rs [`8c9fb2f`](https://github.com/linksplatform/mem-rs/commit/8c9fb2f) (`platform-mem` 0.6.2).

Legend:

- ✅ present and works;
- ⚠️ present but buggy or inconsistent (see the issue);
- ❌ missing.

The "Plan" column is the issue that closes the gap.

## Memory kinds (backends)

| Capability | C# | C++ | mem-rs | Plan |
|---|---|---|---|---|
| Heap memory, resizable | ⚠️ `HeapResizableDirectMemory` (#93) | ⚠️ (#92, #93, #121) | ✅ `Global`, `System`, `Alloc<T, A>` | #93, #107, #92, #121 |
| Memory-mapped file, resizable | ⚠️ `FileMappedResizableDirectMemory` (#96, #97) | ⚠️ (#87, #125) | ✅ `FileMapped<T>` | #96, #97, #87, #125 |
| Temporary mapped file | ✅ | ⚠️ (#122) | ✅ `TempFile<T>` | #122 |
| Anonymous virtual memory | ❌ (#11, PR #91) | ❌ | ✅ `VirtualMem`, `VirtualArray` | #11 |
| Fixed-capacity memory | ⚠️ `ArrayMemory<T>` only (#98) | ✅ `ArrayMemory` | ✅ `ArrayMem`, `InlineMem`, `SliceMem`, boxed | #48, #98 |
| Element-wise file I/O (no mapping) | ⚠️ `FileArrayMemory<T>`: `Seek` is not thread-safe, past-end reads return default | ⚠️ wrong offsets, UB (#123) | ⚠️ `FileArray<T>`: `push` race (linksplatform/mem-rs#48) | #106, #123, linksplatform/mem-rs#48 |
| One array over many files / drives | ❌ (#21, PR #84) | ❌ | ✅ `Segmented<M, F>` | #21 |
| Thread-safe shared memory | ❌ | ❌ | ✅ `Shared<M>`, `WeakShared<M>` | #104 |
| Async memory (I/O thread) | ❌ | ❌ | ✅ `AsyncMem`, `AsyncFileMem` (`async` feature) | #105 |
| Type-erased / dynamic dispatch | ✅ interfaces | ✅ virtual interfaces | ✅ `ErasedMem` | — |
| Static dispatch | ❌ (#75, PR #78) | ⚠️ CRTP partly | ✅ generic traits | #75 |
| Direct memory as array memory | ✅ adapter, but in bytes (#98) | ✅ | ✅ every memory is a slice | #98 |
| Array memory as direct memory | ❌ (#22, PR #83) | ❌ | ✅ | #22 |

## API surface

| Capability | C# | C++ | mem-rs | Plan |
|---|---|---|---|---|
| Length in elements | ⚠️ `Size` mixes bytes and elements | ⚠️ bytes | ✅ `len()` | #98 |
| Initialising growth (`grow_filled`, `grow_zeroed`, `grow_with`, `grow_from_slice`) | ❌, only the `UsedCapacity` counter (P6) | ❌ | ✅ | #100 |
| `shrink`, `truncate`, `clear`, `resize` | ⚠️ through `UsedCapacity` / `ReservedCapacity` (#93) | ⚠️ | ✅ | #100, #93 |
| `reserve`, `reserve_exact`, `shrink_to_fit`, `spare_capacity` | ⚠️ `ReservedCapacity` setter | ⚠️ | ✅ `Resizable` | #100 |
| Typed slice / span view | ❌ pointer only | ⚠️ `std::span` in places | ✅ `Deref<[T]>`, `get`, `iter` | #100 |
| Const / read-only indexer | ✅ C# indexer | ❌ (#89) | ✅ | #89 |
| Read-only file mapping | ❌ | ❌ | ✅ raw views | #110 |
| Pluggable mapping backend | ❌ | ⚠️ mio only | ✅ `Memmap2`, `MmapRs`, `Native` | #110 |
| Flush / range flush / sync | ❌ | ❌ | ✅ `flush`, `flush_range`, `sync`, `Flusher` | #102 |
| Explicit close that reports errors | ⚠️ `Dispose` | ❌ empty `Close()` (#88, #125) | ✅ `close(self)` | #88, #125, #102 |
| Sparse zeroed growth | ❌ | ❌ | ✅ Unix and Windows | #103 |
| Page-exact capacity rounding | ⚠️ +1 page (P2) | ⚠️ (#87) | ✅ `capacity::round_up` | #96, #87 |
| Recovery when a resize fails | ❌ unmapped (P3) | ❌ (#121) | ✅ keeps the old mapping | #97, #121 |
| Typed error model | ❌ BCL exceptions, docs wrong (P5) | ❌ | ✅ `Error` enum | #108, #99 |
| Diagnostics logging | ❌ | ❌ (`std::cout` debug output, #122) | ✅ `log` | #109, #122 |
| Documented on-disk format, cross-language compatible | ❌ (P7) | ❌ | ❌ (linksplatform/mem-rs#50) | #101, linksplatform/mem-rs#50 |
| Soundness for non-POD element types | n/a (`unmanaged` constraint possible) | n/a | ⚠️ (linksplatform/mem-rs#46) | linksplatform/mem-rs#46 |
| Shrink to 0 keeps file data | ✅ | ✅ | ⚠️ (linksplatform/mem-rs#47) | linksplatform/mem-rs#47 |
| Usable from several translation units | n/a | ❌ link error (#124) | n/a | #124 |

## Quality and process

| Capability | C# | C++ | mem-rs | Plan |
|---|---|---|---|---|
| Unit tests per backend | ❌ 1 test | ❌ 1 test | ✅ 18 test files | #111 |
| Property-based tests | ❌ | ❌ | ✅ quickcheck | #111 |
| UB / memory checking | n/a | ❌ (sanitizers proposed) | ✅ miri tests | #116 |
| Benchmarks | ❌ | ❌ | ✅ criterion | #112 |
| Persistence example | ❌ | ❌ | ✅ `examples/doublets_persistence` | #111 |
| Tested README examples | ❌ | ❌ | ✅ doctests | #111 |
| CI on pull requests | ❌ (#113) | ⚠️ only on `edited` (#116) | ✅ | #113, #116 |
| Multi-OS CI | ❌ Ubuntu | ❌ Ubuntu | ✅ Linux, macOS, Windows | #113 |
| Lint / format / docs as errors | ❌, CS1589 warnings (#120) | ❌ | ✅ fmt, clippy, `cargo doc -D warnings` | #113, #120 |
| Actions pinned and safe | ❌ CVE-2025-30066 (#114) | ⚠️ wrong recipe (#115) | ✅ | #114, #115 |
| Changelog fragments + automatic release | ❌ | ❌ | ✅ (duplication bug, linksplatform/mem-rs#49) | #117, linksplatform/mem-rs#49 |
| Up-to-date dependencies | ⚠️ 2016 / 2022 packages (#119) | ✅ conan 2 | ✅ | #119 |
| Rust submodule current | ⚠️ 2022 pin (#118) | — | — | #118 |
| Documentation accurate | ⚠️ #99, #16, #49, #67 | ⚠️ | ⚠️ linksplatform/mem-rs#49 | #99, #16, #49, #67, linksplatform/mem-rs#49 |
