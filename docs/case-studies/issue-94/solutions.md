# Solutions and plans per sub-issue

> **Historical snapshot from November 2026.** See the [current parity review](parity.md)
> for the delivered APIs, regression tests and remaining upstream differences.
> Probe links point to the original checkout. The old probes deliberately exercise
> failing versions and are unsuitable for current release validation.

Each sub-issue of #94 has its own section here, with:

- the proposed solution;
- the work plan;
- libraries that help;
- how to verify the result.

The full issue bodies (problem statement and reproduction) are on GitHub. The dependency order is in [README §6](README.md#6-dependency-graph-and-roadmap).

Cross-cutting conventions for all C# work:

- Target `net8.0` (LTS) and optionally `net10.0`.
- Every change lands with tests (#111), a changelog fragment (#117) and green CI on Linux, macOS and Windows (#113).
- Breaking changes are batched into the 0.5.0 release: #98, #100 and #108.

## A. CI/CD and security (do first)

### #114 Security: compromised `tj-actions/changed-files@v21` (CVE-2025-30066, CVE-2023-51664)

- **Solution:** replace the action with `git diff --name-only "${{ github.event.before }}" "${{ github.sha }}"` (or [`dorny/paths-filter`](https://github.com/dorny/paths-filter)), and pin every remaining third-party action by full commit SHA.
- **Plan:**
  1. Edit `csharp.yml`.
  2. Add `.github/dependabot.yml` for `github-actions`.
  3. Check the logs of runs from 2025-03-14/15. If any ran, rotate `NUGET_TOKEN`.
  4. Close #77.
- **Verify:** Dependabot alerts 1 and 2 are closed; the workflow still detects version changes.

### #113 CI: run tests on pull requests, multi-OS, modern actions

- **Solution:**
  - Use the `pull_request` and `push` triggers.
  - Run `dotnet build -warnaserror` and `dotnet test` on `ubuntu-latest`, `windows-latest` and `macos-latest`, with `actions/checkout@v4`, `actions/setup-dotnet@v4` and `$GITHUB_OUTPUT`.
  - Fix the job names (`pushToNuget`, `publishRelease`).
  - Publish only from `main`.
- **Reference:** [CI-CD best practices](https://github.com/link-assistant/hive-mind/blob/main/docs/CI-CD-BEST-PRACTICES.md); mem-rs `release.yml` as a template (detect-changes → changelog check → lint → test matrix → release).
- **Verify:** a PR shows the checks; the 10 open AI PRs get results once rebased.

### #116 CI: `cpp-test.yml` runs only on `edited`

- **Solution:** use the default `pull_request` types. Add an ASan/UBSan job, with the same flags as [`experiments/issue-94-cpp-probes`](https://github.com/linksplatform/Memory/tree/72fe1591d65d3277b89df3ba2ed5f4f96ecdea0f/experiments/issue-94-cpp-probes), and a two-translation-unit link test (#124).
- **Verify:** opening a PR runs the C++ tests; the sanitizer job fails on `main` until #92 and #121 are fixed.

### #115 CI: `deploy-cpp.yml` publishes `platform.delegates`

- **Solution:** set `recipe_folder` to the Platform.Memory recipe in `linksplatform/conan-center-index` (create the recipe if it is missing), and bump the version.
- **Verify:** a `workflow_dispatch` run builds the `platform.memory` package.

### #117 Changelog fragments and automatic releases

- **Solution:**
  - Add a `changelog.d/` directory with one fragment per PR and a CI check, as in mem-rs.
  - On `main`, bump the version from the fragment types, collect them into `CHANGELOG.md`, **`git rm` the consumed fragments** (avoids the duplication found in linksplatform/mem-rs#49), then `dotnet pack` + `nuget push` and create a GitHub release.
- **Libraries:** [towncrier](https://towncrier.readthedocs.io/), [scriv](https://scriv.readthedocs.io/), or a port of mem-rs `scripts/*.rs` to C# scripts / `dotnet-script`.
- **Verify:** merging a PR with a fragment produces a release and a NuGet version.

### #118 Update the rust submodule pin

- **Solution:** move the submodule to the latest mem-rs release tag; add `package-ecosystem: gitsubmodule` to Dependabot; link [`platform-mem`](https://crates.io/crates/platform-mem) in the README.
- **Verify:** `git submodule status` shows the release tag.

### #119 Remove `System.IO.MemoryMappedFiles` 4.3.0 and refresh dependencies

- **Solution:**
  - Drop the package (it is in the shared framework) and `Microsoft.SourceLink.GitHub` (built into the SDK).
  - Update `Platform.*`.
  - Enable `Nullable`, `AnalysisLevel latest-recommended` and `TreatWarningsAsErrors` in CI.
- **Verify:** `dotnet list package --vulnerable --include-transitive` is empty; the build has no warnings.

### #111 Test-suite parity

- **Solution:**
  - xUnit tests for every class and every probe P1–P7.
  - Model-based property tests: random grow/shrink/write/reopen sequences against a `List<T>` model, with [FsCheck](https://fscheck.github.io/FsCheck/) or [CsCheck](https://github.com/AnthonyLloyd/CsCheck).
  - Coverage with `coverlet.collector`.
  - A persistence example (`examples/`).
  - Update the test SDKs.
- **Plan:** port the structure of mem-rs `tests/*.rs` file by file. They map one-to-one to the backends.
- **Verify:** coverage is reported in CI; every P-probe has a regression test.

### #112 Benchmarks

- **Solution:** a `Platform.Memory.Benchmarks` project using [BenchmarkDotNet](https://benchmarkdotnet.org/), with the scenarios of mem-rs `benches/memory_benchmarks.rs`. Run it through `workflow_dispatch` and keep the results as artifacts.
- **Verify:** the benchmarks run locally and in CI; their results are used to justify #105 and #107.

## B. C# bugs

### #93 Zero-fill underflow when shrinking (C# and C++)

- **Solution:** zero only `[old, new)` when `new > old`, and never when shrinking. In C#, use `NativeMemory.Clear(ptr + old, new - old)`.
- **Verify:** P1 passes; property tests cover shrink then grow.

### #96 Reopen over-reserves a page

- **Solution:** `capacity = RoundUp(Max(size, min), page)` with checked arithmetic, mirroring mem-rs `capacity::round_up`.
- **Blocked by:** #101, because whether reopening adopts the padding depends on the format decision.
- **Verify:** P2 reports 8192; tests cover sizes 0, 1, page−1, page, page+1 and 2·page.

### #97 Failed resize leaves memory unmapped

- **Solution:**
  - Compute and validate the new size first.
  - Extend the file (`RandomAccess.SetLength`).
  - Map the new view, and only then dispose the old one. On Linux, `mremap` can grow in place (#110).
  - If any step fails, keep or re-create the old mapping and rethrow.
- **Verify:** P3 keeps a valid `Pointer`; a test makes the file read-only or requests an impossible size.

### #98 `Size` units

- **Solution:**
  - Add `long Length` (elements) to `IArrayMemory<T>`.
  - Define `IMemory.Size` as bytes everywhere: fix `ArrayMemory<T>`, and correct its constructor docs.
  - Out-of-range reads throw.
  - Ship as 0.5.0 with a migration note.
- **Verify:** P4 shows consistent values; all three implementations pass the same contract tests.

### #99 Negative-capacity docs

- **Solution:** keep throwing (matches mem-rs) and update the XML docs with `<exception>` tags. Once #108 lands, throw the typed exceptions.
- **Verify:** doc review; P5 test.

### #120 Broken `<include>` doc comments (CS1589)

- **Solution:** replace all 15 `<include file='bin\Release\netstandard2.0\...'>` with `/// <inheritdoc/>`. PR #85 already removes them and only needs CI (#113).
- **Unblocks:** #16.
- **Verify:** the build has no CS1589; DocFX shows the inherited indexer docs.

## C. C# features (mem-rs parity)

### #108 Error model

- **Solution:** a `MemoryException` family that derives from the existing BCL types, so current `catch` blocks keep working:
  - `CapacityOverflowException`, `OverGrowException(ToGrow, Available)` and `CapacityBelowUsedException` (`: ArgumentOutOfRangeException`);
  - `AllocationException` (`: OutOfMemoryException`) and `MemoryIOException` (`: IOException`).

  Document them in the XML docs, and add `Try*` variants for hot paths.
- **Verify:** every error path has a test asserting the exception type.

### #100 Typed `RawMem`-style API (`IRawMemory<T> where T : unmanaged`)

- **Solution:**
  - `Length`, `AsSpan()`.
  - `GrowFilled`, `GrowZeroed`, `GrowWith`, `GrowFrom(ReadOnlySpan<T>)`.
  - `Shrink`, `Truncate`, `Clear`, `Resize`.
  - `Reserve`, `ReserveExact`, `ShrinkToFit`.

  Implement it once over `IResizableDirectMemory` through `MemoryMarshal` / `Unsafe`. The existing properties stay as thin wrappers. Growth always initialises the new tail (P6). The `unmanaged` constraint avoids the soundness problem found in linksplatform/mem-rs#46.
- **Libraries:** `System.Memory`, `System.Runtime.CompilerServices.Unsafe`, optionally `CommunityToolkit.HighPerformance`.
- **Verify:** P6 passes; the model-based property tests from #111 run against every backend.

### #101 Uniform on-disk format (with linksplatform/mem-rs#50)

- **Recommended decision:**
  - A file is a raw native-endian array of `T` with no header.
  - While open it is page-rounded.
  - On close it is truncated to the logical length. C# does this already. mem-rs `Drop` / `close` should do the same, which makes `open` adopt exactly the stored elements.
  - Trailing partial elements are an error, not silently dropped.
- **Alternative:** an optional 16-byte header (magic, version, element size, length). It is more robust, but it breaks existing data. Decide on it together in both repositories.
- **Plan:**
  1. Write the spec in both READMEs.
  2. Add cross-language fixture files to both test suites.
  3. Implement C# (#96), C++ (#125, #87) and Rust (linksplatform/mem-rs#50).
- **Verify:** fixtures written by each implementation are read by the others.

### #102 Flush / Sync

- **Solution:** `Flush()`, `Flush(offset, length)` (`MemoryMappedViewAccessor.Flush`, or `msync` through P/Invoke for ranges) and `Sync()` (view flush plus `FileStream.Flush(true)`, i.e. `FlushFileBuffers` / `fsync`). Add an optional periodic flusher (`PeriodicTimer`), and flush on `Dispose`.
- **Verify:** unit tests; a durability test that kills a child process after `Sync()` and checks the file.

### #103 Sparse growth

- **Solution:**
  - Unix: `SetLength` creates holes; never write zeroes.
  - Windows: `DeviceIoControl(FSCTL_SET_SPARSE)` once, if the volume reports `FILE_SUPPORTS_SPARSE_FILES`.
  - Remove `MemoryBlock.Zero` from freshly mapped regions.
- **Verify:** allocated size (`st_blocks` / `GetCompressedFileSize`) stays small after reserving 1 GiB.

### #104 Shared wrapper

- **Solution:** `SharedMemory<T>` with `ReaderWriterLockSlim`. It offers `Read(Func<ReadOnlySpan<T>, TResult>)`, `Write(Action<Span<T>>)` and growth under the write lock, and pointers never escape the lock.
- **Verify:** stress tests with `Parallel.For` that resize while reading.

### #105 Async memory

- **Solution:** `AsyncMemory<T>`: a dedicated I/O thread with a `Channel<Request>`, `ValueTask` results and `IAsyncDisposable`.
- **Libraries:** `System.Threading.Channels`.
- **Verify:** the async benchmark in #112 shows the caller is not blocked; tests mirror mem-rs `tests/async_mem.rs`.

### #106 `FileArrayMemory` on `RandomAccess`

- **Solution:** `SafeFileHandle` + `RandomAccess.Read/Write` at `index * sizeof(T)`; bulk span reads and writes; `Length` in elements; a lock only for length changes (the lesson of linksplatform/mem-rs#48).
- **Verify:** a concurrent read/write test; P4 regression.

### #107 `NativeMemory` heap

- **Solution:** `NativeMemory.AllocZeroed`, `Realloc` + `Clear(tail)` and optional `AlignedAlloc`. Keep the old block when `Realloc` fails.
- **Verify:** BenchmarkDotNet against `Marshal.AllocHGlobal` + `MemoryBlock.Zero`; OOM test.

### #109 Logging

- **Solution:** an optional `ILogger` with `NullLogger` as default, `[LoggerMessage]` source-generated events (map, unmap, resize, truncate, flush, sparse), and optionally an `EventSource`.
- **Verify:** a test logger captures the expected events; benchmarks show no overhead with `NullLogger`.

### #110 Pluggable mappers and read-only views

- **Solution:** an `IMapper` abstraction with two implementations, `MemoryMappedFileMapper` (current behaviour) and `NativeMapper` (`mmap` / `mremap` / `MapViewOfFile`). Add a read-only `FileAccess.Read` mode with a `ReadOnlySpan<T>` view.
- **Unblocks:** #11.
- **Verify:** the same contract tests run against both mappers; a read-only file can be opened.

### #11 `VirtualResizableDirectMemory`

- **Solution:** anonymous `mmap` / `VirtualAlloc(MEM_RESERVE)` of a large address range, committing pages on growth (`VirtualAlloc(MEM_COMMIT)` / `mprotect`), on the #110 native layer. PR #91 exists and should be re-checked against mem-rs `VirtualMem`.
- **Verify:** growth keeps `Pointer` stable without copying.

### #21 `DistributedDirectMemory` (mem-rs `Segmented`)

- **Solution:** one logical `IRawMemory<T>` over N segment memories created by a factory, for example one file per drive, with index → (segment, offset) mapping. PR #84 should be aligned with mem-rs `Segmented` / `SegmentFactory`.
- **Verify:** the property tests from #111 run with segments of 1 page.

### #22 `IArrayMemory` ↔ `IDirectMemory`

- **Solution:** after #98 / #100 every direct memory exposes `Span<T>`. An array memory over pinned storage (`GC.AllocateArray(pinned: true)` / `NativeMemory`) can then expose `Pointer`. Re-check PR #83.

### #48 Non-resizable implementations

- **Solution:** fixed-capacity `IRawMemory<T>` over a span, a pinned array or native memory, mirroring mem-rs `ArrayMem` / `InlineMem` / `SliceMem`; growth past capacity throws `OverGrowException`. Re-check PR #81.

### #75 Static polymorphism

- **Solution:** generic methods constrained on `IRawMemory<T>` (for example `where TMemory : struct, IRawMemory<T>`) together with `static abstract` interface members, so the JIT specialises them, while the interfaces stay for dynamic use (mem-rs `ErasedMem`). Re-check PR #78 after #100.

## D. Documentation

### #16 DocFX does not inherit indexer comments

Fixed by #120 (`<inheritdoc/>`), see PR #85.

### #67 Remove comments for private members

Keep it as a style task (PR #79). Run it after #120 so that the doc tooling is reliable.

### #49 Fix links in README and documentation root

PR #80. Add a link-checker step ([lychee](https://github.com/lycheeverse/lychee-action)) to CI (#113).

### #15 Convert comments to issues

PR #86 (TODO comments → issues #87–#90). Close it once the PR is merged.

## E. C++

### #92 `malloc` / `realloc` paired with `delete`

- **Solution:** free with `std::free`, or switch to `std::unique_ptr<std::byte[], decltype(&std::free)>`.
- **Verify:** the ASan job (#116).

### #121 Copy constructor writes through `nullptr`

- **Solution:** allocate, then copy, then keep the base pointer. Use copy-and-swap, add move operations, and handle `realloc` returning `nullptr`.
- **Verify:** UBSan probe; a gtest with a non-empty source.

### #122 `TemporaryFileMappedResizableDirectMemory`

- **Solution:**
  - Create the file with `mkstemp` / `GetTempFileNameW`.
  - Remove the `std::cout` output.
  - Inherit from `FileMappedResizableDirectMemory`, or forward the whole capacity API.
- **Verify:** tests check capacities and that the file is deleted.

### #123 `FileArrayMemory`

- **Solution:** offsets of `index * sizeof(T)`, binary mode, `seekp` for writes, a proxy object instead of the `reinterpret_cast` `self()`, and `Size()` in elements (or positional I/O, like #106).
- **Verify:** the probe expects `0 0 7 0`.

### #124 ODR / multiple definitions

- **Solution:** mark the functions `inline`, make `PageSize` an `inline` variable, and delete the unused `memory_mapped_file.*` files (mio is the mapper that is actually used).
- **Verify:** the two-translation-unit link test in CI.

### #125 `Close()` never persists `UsedCapacity`

- **Solution:** follow the #101 decision; map exactly `capacity`; keep the old mapping on failure.
- **Related:** #88 (an rvalue `Close() &&` can consume the object and report errors, like mem-rs `close(self)`).

### #87 Capacity rounding

Same formula as #96.

### #88 `Close()` design

Implement it as part of #125.

### #89 `const operator[]`

Uncomment the operator and implement both overloads in `IArrayMemory`, or replace them with `std::span<T>` / `std::span<const T>` accessors.

### #90 Modern `Ranges` usage

Use `Platform.Ranges` with `std::ranges` / gsl checks (mem-rs `utils::range`).

### #42 Complete the C# → C++ translation

Do this after the C++ bugs above, so the translation starts from a correct base. PR #82 should be re-checked once CI runs on PRs.

## F. mem-rs (reported upstream)

| Issue | Proposed fix |
|---|---|
| linksplatform/mem-rs#46 | Adopt stored bytes only for `T: bytemuck::AnyBitPattern` (or behind `unsafe grow_assumed`); otherwise initialise the tail. Add a test with `bool` / `String`. |
| linksplatform/mem-rs#47 | `shrink` / `clear` must not truncate the file below `MIN_FILE_SIZE`, and must not destroy stored data beyond the view. Truncate only to the logical length on close (#101). |
| linksplatform/mem-rs#48 | Make `push` / `extend` atomic under a length lock, or use `fetch_add` on an `AtomicU64` length plus `write_at`. Use `u64` byte offsets, and allow reads without `OverGrow`. |
| linksplatform/mem-rs#49 | Correct the README and lib docs (the backends that are not `RawMem`, the 0.6 install snippet). Deduplicate `CHANGELOG.md`, and make the release script delete the fragments it consumed and write the separator blank lines correctly. |
| linksplatform/mem-rs#50 | Specify the on-disk format together with Memory #101. Report or reject trailing partial elements. Add cross-language fixtures. |
