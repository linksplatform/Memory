# Case study: issue #94, "Plan to catch up with github.com/linksplatform/mem-rs"

> **Historical snapshot from November 2026.** See the [current parity review](parity.md)
> for the delivered APIs, regression tests and remaining upstream differences.
> Probe links point to the original checkout. The old probes deliberately exercise
> failing versions and are unsuitable for current release validation.

- Issue: <https://github.com/linksplatform/Memory/issues/94> (opened 2026-11-29)
- Pull request: <https://github.com/linksplatform/Memory/pull/95>
- Compared versions:
  - Memory `main` at [`bf31e5d`](https://github.com/linksplatform/Memory/commit/bf31e5d): C# `Platform.Memory` 0.4.1 on `net8`, plus the C++ translation.
  - mem-rs `main` at [`8c9fb2f`](https://github.com/linksplatform/mem-rs/commit/8c9fb2f): crate [`platform-mem` 0.6.2](https://crates.io/crates/platform-mem).

The issue limits its own scope to **deep analysis and documentation**. The code changes are planned as separate issues, which are all attached to #94 as sub-issues. This document records the analysis. The other files in this folder are:

| File | Contents |
|---|---|
| [`feature-matrix.md`](feature-matrix.md) | Feature-by-feature comparison of C#, C++ and Rust, with the issue that closes each gap |
| [`evidence.md`](evidence.md) | Reproductions of every bug that was found (C#, C++ and Rust probes) with their output |
| [`solutions.md`](solutions.md) | Proposed solution, plan and helpful libraries for every requirement and sub-issue |
| [`issue-map.md`](issue-map.md) | Generated table of all 51 sub-issues with type, labels, `blocked by` and `blocks` |
| [`data/`](data) | Raw data: issue and PR dumps of both repositories, probe logs, created issues, dependencies |

## 1. Requirements of the issue

Each requirement from the issue text is listed below with how this pull request meets it.

| # | Requirement (issue text) | How it is addressed | Status |
|---|---|---|---|
| R1 | "Check all open issues, make sure they all marked as features/bugs and so on" | All 16 previously open issues (#11–#93) were reviewed. Each got labels (`bug`/`enhancement`/`documentation` plus the new `csharp`, `cpp`, `ci-cd`, `security`, `tests` and `mem-rs-parity`) and a GitHub issue **type** (Bug, Feature or Task). Two mislabelled issues were corrected: #88 and #89 are enhancements, not bugs. See [`issue-map.md`](issue-map.md). | Done |
| R2 | "each of them must also have blockers on dependencies between each other" | 28 `blocked by` relations were added through the GitHub issue-dependencies API ([`data/dependencies-created.txt`](data/dependencies-created.txt), script [`dependencies.sh`](https://github.com/linksplatform/Memory/tree/72fe1591d65d3277b89df3ba2ed5f4f96ecdea0f/experiments/issue-94-triage/dependencies.sh)). The order is explained in [§6](#6-dependency-graph-and-roadmap). | Done |
| R3 | "plan for all missing features or bug fixes … mem-rs already has, and we in C# version missing" | Every mem-rs module, test and CI job was compared with C# and C++ ([`feature-matrix.md`](feature-matrix.md)). Every gap now has an issue (#96–#125) with a proposed design. | Done |
| R4 | "provide all the same feature and use all the best practices, and uniform behavior" | Behaviour differences were reproduced by probes P1–P7 ([`evidence.md`](evidence.md)). The on-disk format and close semantics are a cross-language decision in #101 / linksplatform/mem-rs#50. The best-practice gaps (CI on PRs, multi-OS, property tests, benchmarks, changelog fragments, SHA-pinned actions) are #111–#119. | Done (planned) |
| R5 | "if we find any bugs or missing features there [mem-rs] we should report issues there also" | mem-rs 0.6.2 was reviewed and 5 issues were filed, 3 of them with failing tests that reproduce the bug: linksplatform/mem-rs#46, linksplatform/mem-rs#47, linksplatform/mem-rs#48, linksplatform/mem-rs#49, linksplatform/mem-rs#50. | Done |
| R6 | "both C# and Rust implementations must become best possible" | The plan covers both directions. C# gets the mem-rs feature set; mem-rs gets the soundness, durability and documentation fixes above. C++ bugs found on the way are included too (#121–#125). | Done (planned) |
| R7 | "All existing issues and new issues … should be added to this issue as sub issues" | 51 sub-issues: 16 existing, 30 new in Memory and 5 in mem-rs. Cross-repository sub-issues are supported by GitHub and were used for mem-rs. | Done |
| R8 | "the scope of this issue itself is deep analysis only and docs update" | The first draft changed only documentation and probes. Later PR feedback expanded the scope. It adds this case study, experiments that reproduce the findings, and a README section that links the plan. | Done |
| R9 | "collect data … compile that data to `./docs/case-studies/issue-{id}` folder" | [`data/`](data) holds the JSON dumps of the issues and PRs of both repositories, the probe logs, and the issues and dependencies that were created. | Done |
| R10 | "deep case study analysis (also … search online for additional facts and data)" | This document, [`feature-matrix.md`](feature-matrix.md) and [`evidence.md`](evidence.md). The online sources are listed in [§8](#8-sources). | Done |
| R11 | "list of each and all requirements … propose possible solutions and solution plans for each requirement" | This table plus [`solutions.md`](solutions.md), which has one section per sub-issue. | Done |
| R12 | "check known existing components/libraries, that solve similar problem or can help" | [§7](#7-existing-components-and-libraries) and the "Libraries" lines in [`solutions.md`](solutions.md). | Done |
| R13 | "plan and execute everything in this single pull request" | The original PR commits preserve the triage tools and probes alongside the data and documentation. | Done |

## 2. Timeline

| Date | Event |
|---|---|
| 2019-07-20 | C# `Platform.Memory` split out of LinksPlatform. #11 (virtual memory), #16, #21 and #22 are opened in 2019. |
| 2020-07-22 | #42 "Translate the code from C# to C++". |
| 2021-08-17 / 2022-06-07 | C++ translation merged (#66 auto translation, #68 manual). |
| 2022-05-03 | Rust code moves into [mem-rs](https://github.com/linksplatform/mem-rs). On 2022-07-27 this repository pins the `rust` submodule at `f7f6bf6`, which is still the pin today (#118). |
| 2023-04 – 2023-11 | mem-rs "modern API" (mem-rs PRs #1–#19): `RawMem`, `grow_*`, `Alloc`, `FileMapped`, `ErasedMem`. |
| 2023-07-04 | C++ build moved to conan 2.0 (#76). |
| 2024-01-02 | Dependabot PR #77 bumps `tj-actions/changed-files` 21 → 41. It is never merged. |
| 2025-03-14/15 | `tj-actions/changed-files` supply-chain compromise ([CVE-2025-30066](https://nvd.nist.gov/vuln/detail/CVE-2025-30066)). This repository still uses `@v21` (#114). |
| 2025-07-19 | C# retargeted to `net8` (`bf31e5d`), the last code change on `main`. |
| 2025-09-11 – 09-14 | AI pull requests #78–#86 and #91 opened for the old issues. **No CI ran on any of them**, because `csharp.yml` has no `pull_request` trigger (#113). #86 converts TODO comments into #87–#90. |
| 2025-12 – 2026-04 | mem-rs moves to stable Rust and edition 2024, gets 100% test coverage, async memory, and CI/CD with crates.io releases (mem-rs PRs #21–#35). |
| 2026-10-29 | #92 and #93 are reported (C++ `malloc`/`delete`, zero-fill underflow). |
| 2026-11-28 / 29 | mem-rs 0.5.0 → 0.6.2: resize safety, **explicit C# parity tables**, sparse growth, switchable mappers (mem-rs PRs #37–#45). #94 is opened the same day. |
| 2026-11-29 | This analysis: 30 issues filed here, 5 in mem-rs, 28 dependencies, 51 sub-issues. |

## 3. Starting point

### 3.1 C# library (`csharp/Platform.Memory`, 12 files)

The C# library consists of:

- the interfaces `IMemory.Size`, `IArrayMemory<T>` (indexer), `IDirectMemory.Pointer` and `IResizableDirectMemory.ReservedCapacity/UsedCapacity`;
- the implementations `ArrayMemory<T>`, `FileArrayMemory<T>`, `DirectMemoryAsArrayMemoryAdapter<T>`, `ResizableDirectMemoryBase`, `HeapResizableDirectMemory`, `FileMappedResizableDirectMemory` and `TemporaryFileMappedResizableDirectMemory`.

It has one unit test. The project still references `System.IO.MemoryMappedFiles` 4.3.0 on `net8` (#119), and 15 broken `<include>` doc comments produce CS1589 warnings (#120).

### 3.2 C++ library (`cpp/Platform.Memory`)

The C++ library is a header-only translation of the same classes, built with conan (gtest, mio, platform.collections, ms-gsl). It has one test. On pull requests its CI runs only when the PR description is **edited** (#116). The analysis found that it:

- does not link when included from two translation units (#124);
- writes through `nullptr` in the copy constructor (#121);
- computes wrong `FileArrayMemory` offsets (#123);
- uses `tmpnam` (#122);
- never persists `UsedCapacity` (#125).

These come on top of #92 and #93.

### 3.3 mem-rs (`platform-mem` 0.6.2)

mem-rs has one `RawMem` trait (typed length plus initialising `grow_*` / `shrink` / `truncate` / `resize`) and `Resizable` (capacity). Its backends are:

- `Global`/`System`/`Alloc`, `FileMapped`, `TempFile`, `VirtualMem`;
- `ArrayMem`/`InlineMem`/`SliceMem`/`VirtualArray`, `FileArray`;
- `Segmented`, `Shared`/`WeakShared`, and `AsyncMem`/`AsyncFileMem`.

It also has:

- pluggable mappers (`Memmap2`, `MmapRs`, `Native`) and read-only views;
- `flush` / `flush_range` / `sync` / `Flusher`;
- sparse growth on Unix and Windows;
- a typed `Error`, and `log` diagnostics;
- quickcheck property tests, miri tests, criterion benchmarks and a persistence example;
- three-OS CI with fmt, clippy and doc checks, changelog fragments and automatic releases.

Its README already maps every C# type and every open Memory issue to its Rust counterpart, so the Rust side was built with C# parity in mind. The C# side was never updated.

## 4. Findings

### 4.1 C# behaviour that differs from mem-rs (probes P1–P7, [`evidence.md`](evidence.md#c-probes))

| Probe | C# behaviour | mem-rs behaviour | Issue |
|---|---|---|---|
| P1 | Shrinking `ReservedCapacity` of an empty heap memory throws `toExclusive ('-3072')` | `set_capacity` below capacity releases room | #93 |
| P2 | Reopening an 8192-byte file reserves 12288 bytes and grows the file | `capacity::round_up` adds no page for exact multiples | #96 (C#), #87 (C++) |
| P3 | A failed resize leaves `Pointer == 0` | The old mapping stays valid (mem-rs#38) | #97 |
| P4 | `Size` is 24 (bytes) for `FileArrayMemory`/adapter but 3 (elements) for `ArrayMemory`; reading past the end returns `0` | `len()` is always elements; `get` returns `None` | #98 |
| P5 | Docs say negative capacities become zero, but the code throws | Typed errors | #99, #108 |
| P6 | Bytes cut by a shrink reappear after growing again | `grow_zeroed` / `grow_filled` initialise the tail | #100 |
| P7 | The file is 4096 bytes while open and truncated to `UsedCapacity` (10 bytes) on dispose | The file stays page-rounded; the length is tracked by the application | #101, linksplatform/mem-rs#50 |

### 4.2 C++ defects (sanitizer and link probes, [`evidence.md`](evidence.md#c-probes-1))

- Copy constructor: `runtime error: store to null pointer` (#121).
- `alloc-dealloc-mismatch (malloc vs operator delete)` (#92).
- `FileArrayMemory` writes element 2 at byte offset 2, giving `458752 0 0 0` instead of `0 0 7 0` (#123).
- `multiple definition of memory_mapped_file::mmf_granularity()`: the library cannot be used from two `.cpp` files (#124).
- By code reading: `tmpnam`, debug output to `std::cout`, and unsynchronised capacities in `TemporaryFileMappedResizableDirectMemory` (#122); `Close()` is empty and `MapFile` ignores capacity (#125).

### 4.3 mem-rs defects (reported upstream, [`evidence.md`](evidence.md#mem-rs-review-tests))

| Issue | Finding | Evidence |
|---|---|---|
| linksplatform/mem-rs#46 | `FileMapped` `grow_*` adopts stale file bytes for types that are not valid for every bit pattern. This is unsound: a `bool` read back as byte `2`, and a `String` adopted from garbage, which ends in SIGSEGV. | `review_filemapped_ub.rs` |
| linksplatform/mem-rs#47 | `shrink(0)` / `clear()` on a reopened file truncates it to 0 bytes | `review_filemapped_shrink.rs`: file length 4096 → 0 |
| linksplatform/mem-rs#48 | `FileArray::push` is not atomic: 2000 concurrent pushes give length 1018. Also a 32-bit `byte_offset` overflow, a `set`/`extend` race, and `OverGrow` on reads. | `review_filearray_push.rs` |
| linksplatform/mem-rs#49 | Docs claim that every backend is `RawMem` and derefs to a slice, which is false for `FileArray`, `Segmented`, `Shared` and `AsyncMem`. The README install snippet says 0.5 while the crate is 0.6.2. CHANGELOG: 59 of 67 bullets are duplicated, because release commits did not delete the consumed fragments. | Code reading; CHANGELOG count |
| linksplatform/mem-rs#50 | No specification of the on-disk format or of compatibility with C#. A C#-written 26-byte file opens as `[1, 2, 3]` and the 2 stray bytes are silently dropped. | `review_odd_len.rs` |

### 4.4 Repository and process

- **Security:**
  - `tj-actions/changed-files@v21` is affected by CVE-2025-30066 and CVE-2023-51664. These are both open Dependabot alerts of this repository. PR #77 (v41) fixes only the second one (#114).
  - `std::tmpnam` in C++ (#122).
- **CI coverage:** C# tests never run on PRs (#113), and on pull requests C++ tests run only when the description is edited (#116). This is why 10 open AI PRs (#78–#86, #91) were never tested, and why #121, #123 and #124 went unnoticed.
- **Release process:**
  - `deploy-cpp.yml` publishes `platform.delegates` (#115);
  - there is no changelog or automatic release (#117);
  - the job names have typos.
- **Staleness:** the rust submodule pin is from 2022 (#118); the test SDKs are from 2022 (#111, #119).

## 5. Gap summary

The full table is [`feature-matrix.md`](feature-matrix.md). In short, mem-rs has these features that C# lacks:

- typed initialising API (#100);
- flush and sync (#102);
- sparse growth (#103);
- shared and async wrappers (#104, #105);
- positional-I/O file array (#106);
- modern allocator (#107);
- error model (#108);
- logging (#109);
- mappers and read-only views (#110);
- virtual memory (#11), segmented (#21), slice/pointer unification (#22), fixed-capacity memories (#48), static dispatch (#75);
- property tests, benchmarks and multi-OS CI (#111, #112, #113);
- changelog fragments and releases (#117).

## 6. Dependency graph and roadmap

```mermaid
graph LR
  114["#114 tj-actions CVE"] --> 113["#113 CI on PRs"]
  113 --> 111["#111 test parity"]
  113 --> 112["#112 benchmarks"]
  113 --> 117["#117 changelog + releases"]
  98["#98 Size units"] --> 100["#100 typed RawMem API"]
  108["#108 error model"] --> 100
  98 --> 106["#106 RandomAccess FileArray"]
  98 --> 22["#22 IArrayMemory to IDirectMemory"]
  100 --> 104["#104 Shared"]
  100 --> 105["#105 Async"]
  112 --> 105
  100 --> 21["#21 Distributed / Segmented"]
  100 --> 48["#48 non-resizable"]
  93["#93 zero-fill underflow"] --> 107["#107 NativeMemory"]
  97["#97 resize failure recovery"] --> 103["#103 sparse growth"]
  110["#110 mappers"] --> 11["#11 virtual memory"]
  101["#101 on-disk format"] --> 96["#96 C# reopen overshoot"]
  101 --> 87["#87 C++ capacity"]
  101 --> 125["#125 C++ Close"]
  120["#120 broken include"] --> 16["#16 DocFX indexer"]
  92["#92"] --> 42["#42 C++ translation"]
  93 --> 42
  116["#116 C++ CI trigger"] --> 42
  121["#121"] --> 42
  122["#122"] --> 42
  123["#123"] --> 42
  124["#124"] --> 42
  125 --> 42
```

Arrows point from blocker to blocked. The recommended order of work is:

1. **Make CI trustworthy.** Fix #114, #113 and #116 first, then #115. Every later PR, including the 10 open AI PRs, then gets tested.
2. **Fix bugs that lose or corrupt data.**
   - C#: #97, #98, #99 and #93.
   - C++: #121, #123, #124, #92 and #122.
   - In parallel, decide the on-disk format in #101 together with linksplatform/mem-rs#50. That unblocks #96, #87 and #125.
3. **Build the foundation API.** #108 (errors) and then #100 (typed `RawMem`-style API). Both can ship in a 0.5.0 C# release with a changelog (#117).
4. **Add the features on top of it.** These are independent and can be worked on in parallel:
   - #102, #103, #104, #106, #107, #109, #110;
   - then #105 (needs #112), #21, #48, #22, #11 and #75.
5. **Reach quality parity.** #111 (tests, which grow with every step), #112, #119, #120 → #16, #67, #49, #15, #118.
6. **C++.** Once its blockers are fixed, #42 (completing the translation) and #88, #89, #90.

The existing open PRs map onto this plan as follows:

| PR | Closes | Recommendation |
|---|---|---|
| #77 | — | Superseded by #114 (v41 is still vulnerable) |
| #78 | #75 | Rebase after #113 so it is tested |
| #79 | #67 | Rebase after #113 so it is tested |
| #80 | #49 | Rebase after #113 so it is tested |
| #85 | #16 | Rebase after #113. It also resolves #120: it removes the 15 `<include>` tags. |
| #86 | #15 | Rebase after #113 so it is tested |
| #81 | #48 | Revisit after #100 so that it uses the typed API |
| #83 | #22 | Revisit after #98 / #100 |
| #84 | #21 | Revisit after #100 (compare with mem-rs `Segmented`) |
| #91 | #11 | Revisit after #110 (shared native layer) |
| #82 | #42 | Revisit after the C++ bugs #121–#125 |

## 7. Existing components and libraries

| Need | .NET | C++ | Rust (already used by mem-rs) |
|---|---|---|---|
| Native allocation | [`NativeMemory`](https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.nativememory) (`AllocZeroed`, `Realloc`, `AlignedAlloc`, `Clear`) | `std::malloc`/`realloc`/`free`, `std::pmr` | `allocator-api2` |
| Memory-mapped files | `System.IO.MemoryMappedFiles`; P/Invoke `mmap`/`mremap`/`MapViewOfFile` | [mio](https://github.com/vimpunk/mio) (used), [Boost.Interprocess](https://www.boost.org/doc/libs/release/doc/html/interprocess.html), [llfio](https://github.com/ned14/llfio) | `memmap2`, `mmap-rs`, own `map::Native` |
| Positional file I/O | [`RandomAccess`](https://learn.microsoft.com/dotnet/api/system.io.randomaccess) (.NET 6+) | `pread`/`pwrite`, `ReadFile` with `OVERLAPPED` | `FileExt::read_at` / `seek_read` |
| Durability | `MemoryMappedViewAccessor.Flush` ([FlushViewOfFile](https://learn.microsoft.com/windows/win32/api/memoryapi/nf-memoryapi-flushviewoffile)) plus `FileStream.Flush(true)` ([FlushFileBuffers](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-flushfilebuffers)) | `msync`, `fsync` | `flush`, `sync_all` |
| Sparse files | [`FSCTL_SET_SPARSE`](https://learn.microsoft.com/windows/win32/api/winioctl/ni-winioctl-fsctl_set_sparse), `ftruncate` holes | same | `windows-sys`, `libc` |
| Virtual memory | [`VirtualAlloc`](https://learn.microsoft.com/windows/win32/api/memoryapi/nf-memoryapi-virtualalloc), `mmap(MAP_ANONYMOUS)` | same | `VirtualMem` |
| Typed views | `Span<T>`, `MemoryMarshal`, `Unsafe`, [CommunityToolkit.HighPerformance](https://learn.microsoft.com/dotnet/communitytoolkit/high-performance/introduction) | `std::span`, `gsl::span` (used) | slices, `bytemuck` |
| Thread safety | `ReaderWriterLockSlim`, `System.Threading.Lock` | `std::shared_mutex` | `RwLock` |
| Async I/O thread | [`System.Threading.Channels`](https://learn.microsoft.com/dotnet/core/extensions/channels), `ValueTask` | `std::jthread` + queue | `tokio::sync` channels |
| Logging | [`Microsoft.Extensions.Logging`](https://learn.microsoft.com/dotnet/core/extensions/logger-message-generator) (`LoggerMessage` source generator), `EventSource` | spdlog | `log` |
| Property tests | [FsCheck](https://fscheck.github.io/FsCheck/), [CsCheck](https://github.com/AnthonyLloyd/CsCheck) | [RapidCheck](https://github.com/emil-e/rapidcheck) | `quickcheck` |
| Benchmarks | [BenchmarkDotNet](https://benchmarkdotnet.org/) | Google Benchmark | `criterion` |
| Sanitizers / UB checks | — | ASan / UBSan (used in the probes) | `miri` |
| Changelog fragments | [towncrier](https://towncrier.readthedocs.io/), [scriv](https://scriv.readthedocs.io/), or a port of mem-rs `scripts/` | same | mem-rs `changelog.d` + `rust-script` |

Comparable storage engines that solve the same problem (persistent, growable, memory-mapped arrays) and are worth studying for durability and format decisions:

- [LMDB](http://www.lmdb.tech/doc/) (fixed-size map that is grown explicitly, `msync` on commit);
- [Microsoft FASTER / Tsavorite](https://github.com/microsoft/FASTER) (log-structured, its own device abstraction instead of mmap);
- [SQLite memory-mapped I/O](https://www.sqlite.org/mmap.html), which documents the risks of mmap: I/O errors become signals or exceptions, and writes through the map are not atomic.

## 8. Sources

- mem-rs repository, README "Backends" and "Issues of the C# library" tables, `src/`, `tests/`, `.github/workflows/release.yml` at `8c9fb2f`: https://github.com/linksplatform/mem-rs/tree/8c9fb2f
- CVE-2025-30066: https://nvd.nist.gov/vuln/detail/CVE-2025-30066; CISA alert: https://www.cisa.gov/news-events/alerts/2025/03/18/supply-chain-compromise-third-party-tj-actionschanged-files-cve-2025-30066-and-reviewdogaction; GHSA-mrrh-fwg8-r2c3 and GHSA-mcph-m25j-8j63 (CVE-2023-51664): https://github.com/advisories
- .NET:
  - `NativeMemory`: https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.nativememory
  - `RandomAccess`: https://learn.microsoft.com/dotnet/api/system.io.randomaccess
  - `MemoryMappedFile`: https://learn.microsoft.com/dotnet/api/system.io.memorymappedfiles.memorymappedfile
  - `FileStream.Flush(bool)`: https://learn.microsoft.com/dotnet/api/system.io.filestream.flush
- Win32:
  - `FlushViewOfFile`: https://learn.microsoft.com/windows/win32/api/memoryapi/nf-memoryapi-flushviewoffile
  - `FlushFileBuffers`: https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-flushfilebuffers
  - `FSCTL_SET_SPARSE`: https://learn.microsoft.com/windows/win32/api/winioctl/ni-winioctl-fsctl_set_sparse
  - `VirtualAlloc`: https://learn.microsoft.com/windows/win32/api/memoryapi/nf-memoryapi-virtualalloc
- POSIX:
  - `msync(2)`: https://man7.org/linux/man-pages/man2/msync.2.html
  - `mremap(2)`: https://man7.org/linux/man-pages/man2/mremap.2.html
  - `ftruncate(2)`: https://man7.org/linux/man-pages/man2/ftruncate.2.html
- C++:
  - `std::tmpnam`: https://en.cppreference.com/w/cpp/io/c/tmpnam
  - CWE-377: https://cwe.mitre.org/data/definitions/377.html
  - One Definition Rule: https://en.cppreference.com/w/cpp/language/definition
- GitHub sub-issues and issue dependencies REST API: https://docs.github.com/rest/issues/sub-issues, https://docs.github.com/rest/issues/issue-dependencies
- CI/CD guidelines referenced by the issue tooling: https://github.com/link-assistant/hive-mind/blob/main/docs/CI-CD-BEST-PRACTICES.md
