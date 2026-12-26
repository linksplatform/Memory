# Evidence: reproductions of every finding

> **Historical snapshot from November 2026.** See the [current parity review](parity.md)
> for the delivered APIs, regression tests and remaining upstream differences.
> Probe links point to the original checkout. The old probes deliberately exercise
> failing versions and are unsuitable for current release validation.

Every claim in the case study that is not a direct code reading is reproduced by a script in [`experiments/`](https://github.com/linksplatform/Memory/tree/72fe1591d65d3277b89df3ba2ed5f4f96ecdea0f/experiments). The raw output is in [`data/`](data).

Environment:

- Linux x86-64, page size 4096;
- .NET runtime 10.0.12 (no net8 runtime was available; the library is loaded from source);
- GCC 13.3.0 with `-fsanitize=address,undefined`;
- stable Rust for mem-rs 0.6.2 at `8c9fb2f`.

## C# probes

- Script: [`experiments/issue-94-csharp-probes/Program.cs`](https://github.com/linksplatform/Memory/tree/72fe1591d65d3277b89df3ba2ed5f4f96ecdea0f/experiments/issue-94-csharp-probes/Program.cs)
- Run: `dotnet run --project experiments/issue-94-csharp-probes`
- Output: [`data/csharp-probes.log`](data/csharp-probes.log)

| Probe | Expected (mem-rs behaviour) | Actual (C# 0.4.1) | Issue |
|---|---|---|---|
| P1 | Shrinking `ReservedCapacity` of an empty heap memory from 4096 to 1024 succeeds | `ArgumentOutOfRangeException: toExclusive ('-3072') must be greater than '0'` | #93 |
| P2 | Reopening an 8192-byte file reserves 8192 | `UsedCapacity = 8192, ReservedCapacity = 12288` | #96 |
| P3 | A failed resize keeps the previous mapping | resize threw `ArgumentOutOfRangeException: Specified file length was too large for the file system`; then `Pointer before = 0x74c4c44f0000, after = 0x0, ReservedCapacity = 4096` | #97 |
| P4 | `Size` has one unit for every `IArrayMemory<T>`; reading past the end fails | `FileArrayMemory<long>`: `Size = 24` (bytes), `f[100] = 0`; `ArrayMemory<long>(3).Size = 3` (elements); adapter over 3 longs: `Size = 24` | #98, #106 |
| P5 | The docs match the code | Docs say "If less than zero the value is replaced with zero"; `UsedCapacity = -1` → `ArgumentOutOfRangeException: Argument value [-1] is out of range [0..4096]` | #99 |
| P6 | Bytes cut by a shrink read as zeros after regrowth | `byte[7] after shrink+regrow = 42` | #100 |
| P7 | One on-disk convention across languages | File is 4096 bytes while open and **10 bytes** after `Dispose` (truncated to `UsedCapacity`). mem-rs keeps whole pages. | #101, linksplatform/mem-rs#50 |

## C++ probes

- Scripts: [`experiments/issue-94-cpp-probes/run.sh`](https://github.com/linksplatform/Memory/tree/72fe1591d65d3277b89df3ba2ed5f4f96ecdea0f/experiments/issue-94-cpp-probes/run.sh) (header stubs for `Platform.Ranges` / `Platform.Exceptions` in `stubs.h`) and [`experiments/issue-94-cpp-odr/run.sh`](https://github.com/linksplatform/Memory/tree/72fe1591d65d3277b89df3ba2ed5f4f96ecdea0f/experiments/issue-94-cpp-odr/run.sh)
- Output: [`data/cpp-probes.log`](data/cpp-probes.log), [`data/cpp-odr-probe.log`](data/cpp-odr-probe.log)

```text
== probe: copy                       (#121: copy constructor of HeapResizableDirectMemory with UsedCapacity 16)
/usr/include/c++/13/pstl/algorithm_impl.h:877:81: runtime error: store to null pointer of type 'byte'
== probe: shrink                     (#92)
==29365==ERROR: AddressSanitizer: alloc-dealloc-mismatch (malloc vs operator delete) on 0x519000000080
== probe: fileArray                  (#123)
Size() of 4 x int64 file = 32 (elements expected: 4)
after mem[2] = 7 file holds: 458752 0 0 0 (expected 0 0 7 0)
== again with ASAN alloc_dealloc_mismatch=0
== probe: shrink                     (#93)
shrinking ReservedCapacity from 4096 to 1024
survived
```

`458752 = 7 << 16`: the value was written at **byte** offset 2 instead of element offset 2.

The #93 underflow (`ZeroBlock(ptr, from, to)` with `from > to`) is undefined behaviour by code reading. With GCC 13 the reversed range is iterated zero times, so it does not crash. C# throws instead (P1).

ODR / link probe: two translation units that both include `Platform.Memory.h`:

```text
b.cpp:(.text+0x0): multiple definition of `memory_mapped_file::mmf_granularity()'; a.cpp: first defined here
b.cpp:(.text+0x14): multiple definition of `memory_mapped_file::base_mmf::base_mmf()'
b.cpp:(.text+0x70): multiple definition of `memory_mapped_file::base_mmf::~base_mmf()'
b.cpp:(.text+0x90): multiple definition of `memory_mapped_file::base_mmf::close()'
exit status of link: 1
```

(#124)

## mem-rs review tests

- Tests: [`experiments/issue-94-mem-rs-review/tests/`](https://github.com/linksplatform/Memory/tree/72fe1591d65d3277b89df3ba2ed5f4f96ecdea0f/experiments/issue-94-mem-rs-review/tests)
- Runner: [`run.sh`](https://github.com/linksplatform/Memory/tree/72fe1591d65d3277b89df3ba2ed5f4f96ecdea0f/experiments/issue-94-mem-rs-review/run.sh), which clones mem-rs at `8c9fb2f`, copies the tests and runs them
- Output: [`data/mem-rs-review-tests.log`](data/mem-rs-review-tests.log)

The tests assert the **correct** behaviour, so they fail until mem-rs is fixed.

| Test | Output | Issue |
|---|---|---|
| `review_filemapped_ub::bool_from_stale_file_bytes` | `bool byte = 2`; assertion `grow_filled(1, false) produced a bool with byte 2` | linksplatform/mem-rs#46 |
| `review_filemapped_ub::string_from_previous_run_is_dangling` | `initializer calls = 0, stored_len = 170`, then the process dies with `SIGSEGV: invalid memory reference` | linksplatform/mem-rs#46 |
| `review_filemapped_shrink::*` | `file len before = 4096`, `file len after shrink(0) = 0`; `file len after clear() = 0` | linksplatform/mem-rs#47 |
| `review_filearray_push::concurrent_push_loses_elements` | `pushes = 2000, unique indices returned = 1018, len = 1018` | linksplatform/mem-rs#48 |
| `review_odd_len::open_csharp_style_truncated_file` (passes; documents current behaviour) | A 26-byte C#-style file opens as `adopted = [1, 2, 3]`; the 2 stray bytes are dropped silently | linksplatform/mem-rs#50 |

## Repository evidence

- Dependabot alerts on `main`:
  - GHSA-mrrh-fwg8-r2c3 / CVE-2025-30066 (`tj-actions/changed-files <= 45.0.7`);
  - GHSA-mcph-m25j-8j63 / CVE-2023-51664 (`< 41`).

  Both are in `.github/workflows/csharp.yml` (#114).
- None of the open PRs #77–#86 and #91 has a single check run (`statusCheckRollup` is empty), because `csharp.yml` triggers on `push` to `main` only and `cpp-test.yml` triggers on `pull_request: types: [edited]` only (#113, #116).
- `deploy-cpp.yml` sets `recipe_folder: "platform.delegates"` (#115).
- `.gitmodules` `rust` → mem-rs pinned at `f7f6bf6` (2022-07-27); mem-rs `main` (`8c9fb2f`) is 280 commits ahead (#118).
- Issue and PR dumps of both repositories at the time of the analysis: [`data/memory-issues.json`](data/memory-issues.json), [`data/memory-prs.json`](data/memory-prs.json), [`data/mem-rs-issues.json`](data/mem-rs-issues.json), [`data/mem-rs-prs.json`](data/mem-rs-prs.json); after triage: [`data/memory-issues-after-triage.json`](data/memory-issues-after-triage.json).
