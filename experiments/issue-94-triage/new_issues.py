"""Creates the linksplatform/Memory issues found by the issue #94 analysis.

Run once: python3 -I new_issues.py OUT.json  (needs an authenticated `gh`).
Each spec: key, title, labels, type (Bug/Feature/Task), body.
Already-created keys in OUT.json are skipped, so the script can be resumed.
"""
import json, subprocess, sys, os

BR = "https://github.com/linksplatform/Memory/blob/issue-94-546989791777"
CS = f"{BR}/docs/case-studies/issue-94/README.md"
MAIN = "https://github.com/linksplatform/Memory/blob/bf31e5d"
FOOT = f"\n\n---\nPart of #94 (catch up with [mem-rs](https://github.com/linksplatform/mem-rs)). Analysis and evidence: [case study]({CS})."
PROBES = f"{BR}/experiments/issue-94-csharp-probes/Program.cs"
CPROBES = f"{BR}/experiments/issue-94-cpp-probes"

S = []
def spec(key, title, labels, typ, body):
    S.append(dict(key=key, title=title, labels=labels, type=typ, body=body.strip() + FOOT))

# ---------------- C# bugs ----------------
spec("cs-reopen-overshoot", "[C#] FileMappedResizableDirectMemory over-reserves when reopening a page-aligned file",
     ["bug", "csharp", "mem-rs-parity"], "Bug", f"""
## Problem
[`FileMappedResizableDirectMemory.cs:59`]({MAIN}/csharp/Platform.Memory/FileMappedResizableDirectMemory.cs#L59) computes

```csharp
ReservedCapacity = size > minimumReservedCapacity ? ((size / minimumReservedCapacity) + 1) * minimumReservedCapacity : minimumReservedCapacity;
```

This always adds one more block, even when `size` is already a multiple of `minimumReservedCapacity`. Each reopen grows the file by one page. This is the C# twin of the C++ "TODO: cringe" (#87).

## Reproduction (probe P2, [`experiments/issue-94-csharp-probes`]({PROBES}))
Reopen an 8192-byte file with the default minimum (4096):
- actual: `UsedCapacity = 8192`, **`ReservedCapacity = 12288`**, and the file is grown to 12288 bytes;
- expected (mem-rs `FileMapped`): capacity rounded **up** to whole pages, i.e. 8192.

## Proposed solution
Use `RoundUp(max(size, minimumReservedCapacity), pageSize)`, for example `((size + page - 1) / page) * page` with overflow checks. Do the same in C++ (#87). Add regression tests for sizes 0, 1, page-1, page, page+1 and 2·page.
""")

spec("cs-failed-resize-unmapped", "[C#] A failed ReservedCapacity change leaves FileMappedResizableDirectMemory unmapped (Pointer = 0)",
     ["bug", "csharp", "mem-rs-parity"], "Bug", f"""
## Problem
[`OnReservedCapacityChanged`]({MAIN}/csharp/Platform.Memory/FileMappedResizableDirectMemory.cs#L117-L123) unmaps the file, calls `FileHelpers.SetSize` and then maps it again. If `SetSize` (or the remap) throws, the object is left with **no mapping**: `Pointer == IntPtr.Zero`, while `ReservedCapacity` still reports the old value. The next access dereferences null, or garbage when `Pointer` is cached.

mem-rs fixed the same class of bug in [mem-rs#38](https://github.com/linksplatform/mem-rs/issues/38): on error, the old mapping stays valid.

## Reproduction (probe P3)
`memory.ReservedCapacity = long.MaxValue / 2` →
`ArgumentOutOfRangeException: Specified file length was too large for the file system`. Afterwards `Pointer = 0x0`, `ReservedCapacity = 4096`, file length 4096.

## Proposed solution
- Validate the new size before unmapping. Reserve and extend the file first (`RandomAccess.SetLength` / `FileStream.SetLength`), and only then remap.
- On failure, restore the previous mapping (`try`/`catch` → `MapFile(oldCapacity)`) and rethrow. Base-class state must change only after success.
- Add a regression test that forces a failure, for example a too-large capacity or a read-only file, and checks that `Pointer` is still usable.
""")

spec("cs-size-units", "[C#] IMemory.Size uses different units: bytes in FileArrayMemory/adapter, elements in ArrayMemory",
     ["bug", "csharp", "mem-rs-parity"], "Bug", f"""
## Problem
`IMemory.Size` is documented as "the size of memory in bytes", but `IArrayMemory<T>` users index **elements**:

| Type | `Size` after storing 3 `long`s (probe P4) |
|---|---|
| `ArrayMemory<long>(3)` | **3** (elements) |
| `FileArrayMemory<long>` after `f[2] = 7` | **24** (bytes) |
| `DirectMemoryAsArrayMemoryAdapter<long>` over 24 bytes | **24** (bytes) |

The `ArrayMemory(long size)` constructor XML doc says "Size in bytes", but the value is an element count. Code that loops `for (i = 0; i < mem.Size; i++) mem[i]` overruns by a factor of `sizeof(T)` on two implementations. In addition, `FileArrayMemory` returns `default` for reads past the end (`f[100] == 0`) instead of failing.

mem-rs uses element counts everywhere (`RawMem::len`) and returns `None` / `Err` for out-of-range reads.

## Proposed solution
- `IArrayMemory<T>` gets `long Length` / `Count` in **elements**. Keep `IMemory.Size` in bytes, but fix `ArrayMemory<T>.Size` to `Length * sizeof(T)`, or mark `Size` `[Obsolete]` on array memories. This is a breaking change, so release it as a minor version (0.5.0) with a changelog entry.
- Out-of-range reads throw `ArgumentOutOfRangeException`, or `TryGet` is added.
- Tests cover all three implementations.
""")

spec("cs-negative-docs", "[C#] XML docs say negative capacities are clamped to zero, but the code throws",
     ["bug", "documentation", "csharp"], "Bug", f"""
## Problem
`IResizableDirectMemory.ReservedCapacity` / `UsedCapacity` docs say *"If less than zero the value is replaced with zero"*. [`ResizableDirectMemoryBase`]({MAIN}/csharp/Platform.Memory/ResizableDirectMemoryBase.cs) instead calls `Ensure.Always.ArgumentInRange` and throws.

Probe P5: `UsedCapacity = -1` → `ArgumentOutOfRangeException ... [0..4096]`.

## Proposed solution
Throwing is the safer behaviour, and it matches mem-rs (`Error::CapacityBelowUsed` / `OverGrow`). Update the XML docs (`<exception cref="ArgumentOutOfRangeException">`) and add tests for the boundaries. Review all other XML docs against the code at the same time.
""")

spec("cs-stale-bytes-typed-api", "[C#] Add a typed, initialising grow/shrink API (RawMem parity); stale bytes reappear after shrink + grow",
     ["enhancement", "csharp", "mem-rs-parity"], "Feature", f"""
## Problem
C# exposes only raw `UsedCapacity` / `ReservedCapacity` byte counters. Growing `UsedCapacity` again after shrinking it **exposes stale bytes** (probe P6: the byte `42` comes back). There is also no way to say "grow by N elements filled with X".

mem-rs [`RawMem`](https://github.com/linksplatform/mem-rs/blob/main/src/raw_mem.rs) provides `len`, `grow_filled`, `grow_zeroed`, `grow_with`, `grow_from_slice`, `shrink`, `truncate`, `clear`, `resize`, and `Resizable::{{reserve, reserve_exact, shrink_to_fit, spare_capacity}}`. It also has a typed slice view.

## Proposed solution
Add `IRawMemory<T> where T : unmanaged` with:
- `long Length`;
- `Span<T> AsSpan()` and `Span<T> Slice(long start, int length)`;
- `GrowFilled(long count, T value)`, `GrowZeroed(long count)`, `GrowWith(long count, Func<long, T>)`, `GrowFrom(ReadOnlySpan<T>)`;
- `Shrink(long count)`, `Truncate(long length)`, `Clear()`, `Resize(long length, T fill)`;
- `Reserve(long additional)` and `ShrinkToFit()`.

Implement it once over `IResizableDirectMemory` (heap, file-mapped, temporary) through `MemoryMarshal`/`Unsafe` and `NativeMemory.Clear`. A shrink must not leave readable stale data behind for the next grow: zero the tail on grow, as mem-rs does. Keep the old properties as thin wrappers for compatibility.

Libraries: `System.Memory` (`Span<T>`, `MemoryMarshal`), `System.Runtime.CompilerServices.Unsafe`, optionally `CommunityToolkit.HighPerformance` (`Span2D`, `MemoryOwner<T>`).
""")

spec("cs-file-format", "Uniform on-disk format: C# truncates mapped files to UsedCapacity bytes, mem-rs keeps whole pages",
     ["enhancement", "csharp", "cpp", "mem-rs-parity", "documentation"], "Feature", f"""
## Problem
The three implementations persist and reopen files differently (probe P7, mem-rs#50 table):

| | C# 0.4.1 | C++ | Rust `FileMapped` 0.6.2 |
|---|---|---|---|
| Size while open | ReservedCapacity | ReservedCapacity | whole pages ≥ `MIN_FILE_SIZE` |
| Size after close | truncated to **UsedCapacity bytes** (e.g. 10) | not truncated (`Close()` is empty, #88) | stays page-rounded |
| Logical length on reopen | whole file length | whole file length | whole elements, adopted by `open` |

So a file written by mem-rs and opened by C# reports the zero page padding as used data. A file written by C# opens in mem-rs with any trailing partial element silently dropped (verified, see mem-rs#50).

## Proposed solution (decision needed)
1. Write down the format in a shared spec (README of each implementation): raw native `T` array, no header, logical length = file length / `sizeof(T)`.
2. Choose one close policy for all three. **Recommended:** mem-rs semantics. Keep whole pages, and record the logical length either (a) by truncating to the used length on close, which C# already does and mem-rs could do in `Drop`, or (b) in an optional 8-byte header / sidecar. (a) is compatible with all existing data.
3. Add cross-implementation fixture tests: files written by C# are read by Rust and C++, and the other way round.

Related: mem-rs#50, #88, #87.
""")

# ---------------- C# features ----------------
spec("cs-flush", "[C#] Add Flush / FlushRange / Sync durability API to file-mapped memory",
     ["enhancement", "csharp", "mem-rs-parity"], "Feature", """
## Problem
C# has no way to make sure that data written through a mapping reaches the disk. `MemoryMappedViewAccessor.Flush()` only calls `FlushViewOfFile`, which does not flush file metadata or the disk cache (`FlushFileBuffers` / `fsync` is needed). mem-rs offers `flush`, `flush_async`, `flush_range`, `sync` and a background `Flusher`.

## Proposed solution
- `void Flush()` and `void Flush(long offset, long length)`, implemented with `MemoryMappedViewAccessor.Flush` / `msync(MS_SYNC)`.
- `void Sync()`: `FileStream.Flush(flushToDisk: true)` (which calls `FlushFileBuffers` / `fsync`) after the view flush.
- Optional `FlushAsync` and an opt-in periodic flusher (`PeriodicTimer`).
- Document the guarantees, and flush on `Dispose` (configurable).

References:
- [FlushViewOfFile](https://learn.microsoft.com/windows/win32/api/memoryapi/nf-memoryapi-flushviewoffile): according to its remarks, it neither flushes file metadata nor waits for the hardware disk cache; for durability, call `FlushFileBuffers` afterwards;
- [msync(2)](https://man7.org/linux/man-pages/man2/msync.2.html).
""")

spec("cs-sparse", "[C#] Grow file-mapped memory sparsely (Windows FSCTL_SET_SPARSE, Unix ftruncate holes)",
     ["enhancement", "csharp", "mem-rs-parity"], "Feature", """
## Problem
Growing a `FileMappedResizableDirectMemory` reserves real disk space for zero pages on NTFS. mem-rs keeps zeroed growth sparse on Unix and on Windows file systems that support sparse ranges (mem-rs#39, mem-rs#43). This matters for doublets stores that reserve large capacities up front.

## Proposed solution
- Unix: extend with `ftruncate` / `RandomAccess.SetLength`, which creates holes. Never write zeroes explicitly; mapping a new region already reads as zero.
- Windows: once per file, `DeviceIoControl(FSCTL_SET_SPARSE)` (P/Invoke), guarded by `GetVolumeInformation` → `FILE_SUPPORTS_SPARSE_FILES`; then `SetLength`.
- Avoid `MemoryBlock.Zero` over freshly mapped regions.
- Tests check allocated size (`stat.st_blocks`, `GetCompressedFileSize`) on CI runners that support it.

References:
- [FSCTL_SET_SPARSE](https://learn.microsoft.com/windows/win32/api/winioctl/ni-winioctl-fsctl_set_sparse);
- [Sparse files](https://learn.microsoft.com/windows/win32/fileio/sparse-files).
""")

spec("cs-shared", "[C#] Add a thread-safe Shared memory wrapper",
     ["enhancement", "csharp", "mem-rs-parity"], "Feature", """
## Problem
None of the C# memories are thread-safe. A resize unmaps and remaps (or reallocs), which invalidates every pointer another thread holds. mem-rs has `Shared<M>` / `WeakShared<M>` (an `RwLock` around any backend; reads and writes go through closures, and it survives panics).

## Proposed solution
`SharedMemory<T>` wrapping an `IRawMemory<T>`:
- `ReaderWriterLockSlim` (or `System.Threading.Lock` on .NET 9+ for writers);
- `Read(Func<ReadOnlySpan<T>, TResult>)`, `Write(Action<Span<T>>)`, `Grow…` / `Shrink…` under the write lock;
- no raw pointer escapes the lock.

Optionally `WeakReference`-based handles. Add stress tests with `Parallel.For` (cf. mem-rs#48 for a race found in mem-rs itself).
""")

spec("cs-async", "[C#] Add asynchronous memory access (I/O thread / channels) with benchmarks",
     ["enhancement", "csharp", "mem-rs-parity"], "Feature", """
## Problem
mem-rs has `AsyncMem` / `AsyncFileMem` (feature `async`). They move blocking mapping and resizing work to a dedicated I/O thread, using tokio channels. C# has no async API, so a page fault or a resize of a large mapping blocks the caller's thread (an `async` request path, for example).

## Proposed solution
`AsyncMemory<T>`: one dedicated thread owns the `IRawMemory<T>`. Requests go through `System.Threading.Channels.Channel<T>` and are answered with `ValueTask<TResult>`:
- `ReadAsync(start, count)`, `WriteAsync(start, ReadOnlyMemory<T>)`, `GrowAsync`, `FlushAsync`;
- `IAsyncDisposable`.

Measure against the sync API with BenchmarkDotNet; see the benchmarks issue.
""")

spec("cs-randomaccess", "[C#] Reimplement FileArrayMemory with RandomAccess positional I/O (thread-safe, no shared Seek)",
     ["enhancement", "csharp", "mem-rs-parity"], "Feature", f"""
## Problem
[`FileArrayMemory<T>`]({MAIN}/csharp/Platform.Memory/FileArrayMemory.cs#L34-L48) uses one `FileStream` and `Seek` + `Read`/`Write`. Two threads that index it interleave `Seek` and corrupt each other's reads and writes. It also returns `default` for reads past the end (see the Size-units issue).

mem-rs `FileArray` uses positional `read_at` / `write_at` (pread/pwrite, `seek_read` on Windows).

## Proposed solution
- Use `SafeFileHandle` + `System.IO.RandomAccess.Read/Write(handle, Span<byte>, long fileOffset)` (.NET 6+, thread-safe, no file position).
- Add bulk `Read(long index, Span<T>)` / `Write(long index, ReadOnlySpan<T>)`.
- Define `Length` in elements.
- Out-of-range reads throw.
- Serialise length-changing operations: take the lesson from mem-rs#48, where `push` was not atomic.

Reference: [RandomAccess class](https://learn.microsoft.com/dotnet/api/system.io.randomaccess).
""")

spec("cs-nativememory", "[C#] Modernise HeapResizableDirectMemory with NativeMemory (Realloc/Clear/AlignedAlloc)",
     ["enhancement", "csharp", "mem-rs-parity"], "Feature", f"""
## Problem
[`HeapResizableDirectMemory`]({MAIN}/csharp/Platform.Memory/HeapResizableDirectMemory.cs#L57-L74) uses `Marshal.AllocHGlobal` / `ReAllocHGlobal` / `FreeHGlobal` and zeroes with `MemoryBlock.Zero` (a `Parallel.For` in Platform.Unsafe). On .NET 6+, `System.Runtime.InteropServices.NativeMemory` is the supported low-level allocator:
- `AllocZeroed` gets calloc-style zero pages from the OS, so there is no extra pass;
- `Realloc`, `Clear`, `AlignedAlloc` / `AlignedRealloc` are available.

mem-rs `Alloc<T, A>` is generic over the allocator (`Global` / `System` / custom). It zeroes only new tails, and is panic- and OOM-safe.

## Proposed solution
- Use `NativeMemory.AllocZeroed` for the first allocation, and `NativeMemory.Realloc` + `NativeMemory.Clear(newTail)` for growth.
- Optionally offer alignment (`AlignedAlloc`) so it can be used with SIMD.
- Keep `Pointer` stable on failure: `Realloc` returns null → throw `OutOfMemoryException` without losing the old block.
- Compare with the current code using BenchmarkDotNet.

Reference: [NativeMemory](https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.nativememory).
""")

spec("cs-errors", "[C#] Define and document an error model matching mem-rs Error (capacity overflow, over-grow, below-used, alloc)",
     ["enhancement", "csharp", "mem-rs-parity"], "Feature", """
## Problem
C# throws whatever `Ensure.Always` / the BCL happens to throw, mostly `ArgumentOutOfRangeException`. Callers cannot tell "capacity too large" from "shrink below used" from "OS refused". mem-rs has `enum Error { CapacityOverflow, OverGrow { to_grow, available }, CapacityBelowUsed, AllocError, System(io::Error) }`.

## Proposed solution
- Add a `MemoryException` hierarchy, or a `MemoryError` enum plus exception:
  - `CapacityOverflowException`;
  - `OverGrowException(ToGrow, Available)`;
  - `CapacityBelowUsedException`;
  - `AllocationException` (wraps `OutOfMemoryException` / `IOException`).

  Derive them from the existing BCL types (`ArgumentOutOfRangeException`, `IOException`), so current catch blocks keep working.
- Document every exception in the XML docs.
- Optionally add a `Try…` pattern (`bool TryGrow(...)`) for hot paths.
""")

spec("cs-logging", "[C#] Add optional diagnostics logging (Microsoft.Extensions.Logging), off by default",
     ["enhancement", "csharp", "mem-rs-parity"], "Feature", """
## Problem
mem-rs logs mapping, remapping, truncation and sparse decisions through the `log` facade, so field problems (for example "why did my file grow?") can be traced. C# has no diagnostics.

## Proposed solution
- Accept an optional `ILogger` (`Microsoft.Extensions.Logging.Abstractions`; `NullLogger` by default, so there is no runtime cost).
- Use `[LoggerMessage]` source-generated log methods for map, unmap, resize, truncate, flush and sparse.
- Alternatively, or in addition, an `EventSource` for `dotnet-trace`.
- Disabled by default.
""")

spec("cs-mappers-readonly", "[C#] Pluggable mapping backends and read-only views",
     ["enhancement", "csharp", "mem-rs-parity"], "Feature", """
## Problem
C# always maps through `System.IO.MemoryMappedFiles` with read/write access. mem-rs makes the mapper pluggable:
- `Memmap2`, `MmapRs`, `Native`;
- read-only views (`raw_view`);
- `VirtualMem` on anonymous mappings.

Read-only access is needed to open stores from read-only media or to share files between processes safely.

## Proposed solution
- Introduce `IMapper` with `Map(SafeFileHandle, long capacity, access)`, `Unmap` and `Flush`.
- Implementations:
  - `MemoryMappedFileMapper` (current behaviour);
  - `NativeMapper`, a direct P/Invoke to `mmap` / `mremap` (Linux can grow without unmapping) and `MapViewOfFile` / `CreateFileMapping`.
- Add `FileMappedResizableDirectMemory(path, FileAccess.Read)` and a `ReadOnlySpan<T>` view.
- Related: VirtualResizableDirectMemory (#11) can reuse the same native layer.
""")

# ---------------- tests / CI ----------------
spec("tests-parity", "[C#] Test-suite parity with mem-rs: every implementation, property tests, coverage, persistence example",
     ["enhancement", "tests", "csharp", "mem-rs-parity"], "Feature", """
## Problem
The C# library has **one** test (`HeapResizableDirectMemoryTests`), and the C++ library has one, which uses the broken copy constructor. mem-rs has unit tests per backend, doctested README examples, quickcheck property tests, miri runs, coverage reporting, multi-OS CI and a doublets persistence example.

## Proposed solution
- xUnit tests for every class (`ArrayMemory`, `FileArrayMemory`, adapters, heap, file-mapped, temporary). Cover open, grow, shrink, reopen, dispose, error paths and every probe P1–P7 from the #94 case study.
- Property-based tests with [FsCheck](https://fscheck.github.io/FsCheck/) or CsCheck: random sequences of grow/shrink/write/reopen compared against a `List<T>` model, like mem-rs quickcheck.
- Coverage with `coverlet.collector` (already referenced) and a report upload.
- A persistence example under `examples/`: write, reopen, verify.
- Update the test stack: `Microsoft.NET.Test.Sdk` 17.1.0 → current, xunit 2.4.1 → xunit v3 (or 2.9.x), coverlet 3.1.2 → current.
""")

spec("bench", "[C#] Add BenchmarkDotNet benchmarks comparable to mem-rs criterion benches",
     ["enhancement", "tests", "csharp", "mem-rs-parity"], "Feature", """
## Problem
mem-rs has criterion benchmarks (sync vs async, backends). C# has none, so modernisations (NativeMemory, RandomAccess, sparse growth, Span API) cannot be measured.

## Proposed solution
Add a `Platform.Memory.Benchmarks` project with [BenchmarkDotNet](https://benchmarkdotnet.org/):
- grow by N, random read/write, sequential write, reopen, `FileArrayMemory` vs mapped, heap vs NativeMemory;
- the same scenarios as mem-rs `benches/`, so results are comparable.

Run them in CI on demand (`workflow_dispatch`) and publish the results as an artifact.
""")

spec("ci-pr", "CI: run C# (and C++) tests on pull requests, multi-OS, and modernise csharp.yml",
     ["bug", "ci-cd"], "Bug", f"""
## Problem
[`.github/workflows/csharp.yml`]({MAIN}/.github/workflows/csharp.yml) has these defects:
- it triggers only on `push` to `main`, so **C# tests never run on pull requests**;
- it uses `actions/checkout@v1` and the deprecated `::set-output`;
- jobs are misnamed (`pusnToNuget`, `publiseRelease`);
- it runs only on Ubuntu.

mem-rs CI runs on every PR, on Linux, macOS and Windows, with clippy/fmt/docs/MSRV/coverage checks.

## Proposed solution
- Add `pull_request` triggers.
- Use a `dotnet test` matrix over `ubuntu-latest`, `windows-latest` and `macos-latest`.
- Use `actions/checkout@v4` and `actions/setup-dotnet@v4`, and write outputs to `$GITHUB_OUTPUT`.
- Fix the job names.
- Treat warnings as errors in CI once the CS1589 issue is fixed.
- Keep publishing on `main` only.

See https://github.com/link-assistant/hive-mind/blob/main/docs/CI-CD-BEST-PRACTICES.md.
""")

spec("ci-tj-actions", "Security: csharp.yml uses compromised tj-actions/changed-files@v21 (CVE-2025-30066)",
     ["bug", "security", "ci-cd"], "Bug", """
## Problem
`.github/workflows/csharp.yml` uses `tj-actions/changed-files@v21`. In March 2025 the action's tags were retargeted to a malicious commit that dumped CI secrets into the workflow logs ([CVE-2025-30066](https://nvd.nist.gov/vuln/detail/CVE-2025-30066), [CISA alert](https://www.cisa.gov/news-events/alerts/2025/03/18/supply-chain-compromise-third-party-tj-actionschanged-files-cve-2025-30066-and-reviewdogaction)). The Dependabot PR #77 only moves to `v41`, which is **still** an affected tag range.

## Proposed solution
- Remove the dependency: use `git diff --name-only ${{ github.event.before }} ${{ github.sha }}`, or `dorny/paths-filter`. Alternatively, upgrade to `tj-actions/changed-files` **v46.0.1+ pinned by full commit SHA**.
- Pin all third-party actions by SHA, and let Dependabot update the SHAs.
- Rotate the secrets used by this workflow (`NUGET_TOKEN`, …) if the workflow ran between 2025-03-14 and 2025-03-15. Check the run logs for base64 blobs.
- Close #77 as superseded.
""")

spec("ci-deploy-cpp", "CI: deploy-cpp.yml publishes the wrong conan recipe (recipe_folder: platform.delegates)",
     ["bug", "ci-cd", "cpp"], "Bug", f"""
## Problem
[`.github/workflows/deploy-cpp.yml`]({MAIN}/.github/workflows/deploy-cpp.yml) passes `recipe_folder: "platform.delegates"`, which is copied from the Delegates repository. The C++ package of **this** repository (Platform.Memory) is never built or published from its own recipe.

## Proposed solution
Point the workflow at the Platform.Memory conan recipe in linksplatform/conan-center-index (`recipes/platform.memory`), or add one if it is missing. Bump the package version, and run the workflow on `workflow_dispatch` to verify.
""")

spec("ci-cpp-trigger", "CI: cpp-test.yml runs on pull requests only for 'edited' events",
     ["bug", "ci-cd", "cpp"], "Bug", f"""
## Problem
[`.github/workflows/cpp-test.yml`]({MAIN}/.github/workflows/cpp-test.yml) has `pull_request: types: [edited]`. The C++ tests therefore run only when a PR **description** is edited, never when it is opened or pushed to (`opened`, `synchronize`, `reopened`). This is why the C++ bugs #92, #93 and the copy-constructor and link problems went unnoticed.

## Proposed solution
Use the default `pull_request` types plus `push` to `main`. Add sanitizer builds (`-fsanitize=address,undefined`) like the probes in [`experiments/issue-94-cpp-probes`]({CPROBES}).
""")

spec("ci-changelog-release", "CI: changelog fragments and automated releases for C# and C++ (as in mem-rs)",
     ["enhancement", "ci-cd", "mem-rs-parity"], "Feature", """
## Problem
mem-rs requires a `changelog.d/` fragment per PR. It bumps the version, collects the changelog, publishes to crates.io and creates a GitHub release automatically. C# releases depend on manually editing `VersionPrefix` and `PackageReleaseNotes`. There is no CHANGELOG.md, and C++ has no versioning at all.

## Proposed solution
- Add `changelog.d/` and a PR check that a fragment exists (mem-rs `scripts/check-changelog-fragment.rs` can be ported, or use [towncrier](https://towncrier.readthedocs.io/) / [scriv](https://scriv.readthedocs.io/)).
- A release job on `main`: bump the version, collect the fragments into `CHANGELOG.md`, `git rm` the fragments (avoid the duplication bug found in mem-rs#49), `dotnet pack` + `nuget push`, then create a GitHub release.
- Add version badges to the README.
""")

spec("rust-submodule", "Update the rust submodule pin (2022 f7f6bf6 → mem-rs 0.6.2) and keep it current",
     ["enhancement", "ci-cd", "mem-rs-parity"], "Task", """
## Problem
`.gitmodules` points `rust/` at https://github.com/linksplatform/mem-rs, pinned at `f7f6bf6` (2022-07-27, "Migration to `Unlicense`"). That is 280 commits behind `v0.6.2`. Readers of this repository therefore see a 2022 nightly-only Rust implementation.

## Proposed solution
- Bump the submodule to the latest mem-rs release tag.
- Add Dependabot `gitsubmodule` updates (`.github/dependabot.yml`), or a scheduled workflow that opens a PR when mem-rs publishes a release.
- Mention in the README that the Rust implementation lives in mem-rs and is published as [`platform-mem`](https://crates.io/crates/platform-mem).
""")

spec("cs-deps", "[C#] Remove unnecessary System.IO.MemoryMappedFiles 4.3.0 package and refresh dependencies",
     ["enhancement", "csharp", "dependencies"], "Task", """
## Problem
`Platform.Memory.csproj` targets `net8` but still references `System.IO.MemoryMappedFiles` 4.3.0 (2016). The type is part of the shared framework since .NET Core 2.0, and the package pulls in an old dependency graph that vulnerability scanners flag. `Microsoft.SourceLink.GitHub` 1.1.1 is also built into the .NET 8 SDK.

## Proposed solution
- Remove both package references.
- Update `Platform.*` dependencies to their latest versions.
- Enable `<EnableNETAnalyzers>` / `<AnalysisLevel>latest-recommended</AnalysisLevel>` and `<Nullable>enable</Nullable>`, and fix the CS8618 warning on `_accessor`.
- Consider multi-targeting `net8.0;net10.0` (current LTS releases).
""")

spec("cs-xml-include", "[C#] Broken <include file='bin\\Release\\netstandard2.0\\Platform.Memory.xml'> doc comments (CS1589 warnings)",
     ["bug", "documentation", "csharp"], "Bug", """
## Problem
15 members use `/// <include file='bin\\Release\\netstandard2.0\\Platform.Memory.xml' .../>`. That path no longer exists: the project targets `net8`, and the path uses Windows separators. Every build emits CS1589 ("Unable to include XML fragment"), and the generated docs for those members are empty. #16 (DocFX indexer comments) is a symptom of the same approach.

## Proposed solution
Replace every `<include>` with `/// <inheritdoc/>` (C# 9+), which also fixes #16. Then turn CS1589 / CS1591 into errors in CI so that this cannot come back.
""")

# ---------------- C++ bugs ----------------
spec("cpp-copy-ctor", "[C++] HeapResizableDirectMemory copy constructor writes through nullptr and stores the end iterator as Pointer",
     ["bug", "cpp"], "Bug", f"""
## Problem
[`HeapResizableDirectMemory.h:41-51`]({MAIN}/cpp/Platform.Memory/HeapResizableDirectMemory.h#L41-L51):

```cpp
HeapResizableDirectMemory(const HeapResizableDirectMemory& other)
{{
    auto mem = Internal::as_bytes(other.Pointer(), other.UsedCapacity());
    Pointer() = std::copy(std::execution::par_unseq, mem.begin(), mem.end(), static_cast<std::byte*>(Pointer()));
    ReservedCapacity(other.ReservedCapacity());
    UsedCapacity(other.UsedCapacity());
}}
```

- `Pointer()` is still `nullptr` when `std::copy` runs, so the bytes are written to address 0.
- The result of `std::copy` (the **end** iterator) is stored as `Pointer()`, and `realloc` is later called on it.
- `OnReservedCapacityChanged` also loses the old block when `realloc` fails (`Pointer() = std::realloc(Pointer(), …)`).

The existing test `GetLastByteByCopy` passes this constructor only because `UsedCapacity()` is 0 there: zero bytes are copied, the "end iterator" is `nullptr`, and `realloc(nullptr, n)` behaves like `malloc`. The test then reads an uninitialised byte of a fresh block and does not check the copy.

## Reproduction
[`experiments/issue-94-cpp-probes`]({CPROBES}), GCC 13 with `-fsanitize=address,undefined`, copying a memory with `UsedCapacity(16)`:

```
/usr/include/c++/13/pstl/algorithm_impl.h:877:81: runtime error: store to null pointer of type 'byte'
```

## Proposed solution
- Allocate first (`ReservedCapacity(other.ReservedCapacity())`), then copy into the new block, and keep `Pointer()` pointing at the block start.
- Use the copy-and-swap idiom; add a move constructor and move assignment.
- Handle a `realloc` that returns `nullptr` (throw `std::bad_alloc` and keep the old block).
- Add a gtest with a non-empty source.
""")

spec("cpp-tempfile", "[C++] TemporaryFileMappedResizableDirectMemory: insecure tmpnam in CWD, prints to stdout, capacities never synced",
     ["bug", "cpp", "security"], "Bug", f"""
## Problem
[`TemporaryFileMappedResizableDirectMemory.h`]({MAIN}/cpp/Platform.Memory/TemporaryFileMappedResizableDirectMemory.h):
1. `std::filesystem::current_path() / std::tmpnam(nullptr)`:
   - `std::tmpnam` is deprecated and racy (a TOCTOU temp-file vulnerability, [CWE-377](https://cwe.mitre.org/data/definitions/377.html); GCC warns "the use of `tmpnam` is dangerous");
   - `tmpnam` returns an absolute path under `/tmp`, so the `current_path() /` part is dead code. The intent was clearly a file in the current directory, while C# uses `Path.GetTempFileName()`.
2. The destructor executes `std::cout << base.Path;`, which is debug output in library code.
3. The class **inherits** `ResizableDirectMemoryBase` **and** wraps a separate `FileMappedResizableDirectMemory base`. Only `Pointer()` and `OnReservedCapacityChanged` are forwarded. The wrapper's own `_reservedCapacity` / `_usedCapacity` are never synced with the wrapped object, and the constructor never calls `ReservedCapacity(...)` on the wrapper, so `ReservedCapacity()` reports 0 while a page is mapped.

## Proposed solution
- Create the file with `mkstemp` / `GetTempFileNameW` (or `std::filesystem::temp_directory_path()` + a random name opened with `O_EXCL`).
- Remove the output.
- Derive from `FileMappedResizableDirectMemory` (make it non-`final`), or delegate **all** of the capacity API.
- Add tests.
""")

spec("cpp-filearray", "[C++] FileArrayMemory: wrong byte offset (index instead of index*sizeof), UB self() cast, text mode, Size in bytes",
     ["bug", "cpp"], "Bug", f"""
## Problem
[`FileArrayMemory.h`]({MAIN}/cpp/Platform.Memory/FileArrayMemory.h):
1. `seekg(current_index)` is missing `* sizeof(TElement)`, so element *i* is read from and written to byte offset *i*.
2. `self()` does `reinterpret_cast<T&>(*this)` from the `_Index` **member** subobject to the whole `FileArrayMemory`. The member is not at offset 0 (it comes after `_file`, `path` and `current_index`), so this is undefined behaviour. It only works by accident with `[[no_unique_address]]` on some compilers.
3. Writes use `seekg` instead of `seekp`.
4. `std::fstream(path)` opens in text mode, without `std::ios::binary`, which corrupts data on Windows. It also fails if the file does not exist; C# creates it.
5. `Size()` returns the file size in **bytes** (the same unit problem as in C#).

## Reproduction
[`experiments/issue-94-cpp-probes`]({CPROBES}), a 4 × int64 file, `mem[2] = 7`:

```
Size() of 4 x int64 file = 32 (elements expected: 4)
after mem[2] = 7 file holds: 458752 0 0 0 (expected 0 0 7 0)
```

(458752 = 7 << 16: the value landed at byte offset 2.)

## Proposed solution
- Rewrite it with positional I/O (`pread` / `pwrite`, `ReadFile` with `OVERLAPPED` offsets), as mem-rs `FileArray` does, or with `std::fstream` in binary mode, using `seekp` / `seekg` at `index * sizeof(TElement)`.
- Return a proxy object that holds `(FileArrayMemory&, index)` instead of the `reinterpret_cast` trick.
- `Size()` in elements.
- Tests.
""")

spec("cpp-odr", "[C++] Platform.Memory.h includes memory_mapped_file.cpp and defines non-inline functions in headers (multiple definition link errors)",
     ["bug", "cpp"], "Bug", f"""
## Problem
`Platform.Memory.h` does `#include "memory_mapped_file.cpp"`. The headers also define non-`inline` functions and variables at namespace scope:
- `Internal::page_size()` and `Internal::PageSize` (ResizableDirectMemoryBase.h);
- `Internal::as_bytes` and `Internal::ZeroBlock` (HeapResizableDirectMemory.h).

Any program with **two** translation units that include `Platform.Memory.h` fails to link.

## Reproduction
[`experiments/issue-94-cpp-odr`]({BR}/experiments/issue-94-cpp-odr):

```
b.cpp:(.text+0x0): multiple definition of `memory_mapped_file::mmf_granularity()'; a.cpp: first defined here
b.cpp:(.text+0x14): multiple definition of `memory_mapped_file::base_mmf::base_mmf()'
...
exit status of link: 1
```

## Proposed solution
- Mark all namespace-scope functions `inline`, and make `PageSize` an `inline` variable (or a function with a static local).
- Stop including the `.cpp`: either make it header-only with `inline`, or remove the unused `memory_mapped_file.*` files, since `mio` is what is actually used.
- Each header should be self-contained (`#pragma once` plus its own includes).
- Add a two-TU test to the CMake test target.
""")

spec("cpp-close-truncate", "[C++] FileMappedResizableDirectMemory never persists UsedCapacity: Close() is empty and MapFile ignores capacity",
     ["bug", "cpp", "mem-rs-parity"], "Bug", f"""
## Problem
[`FileMappedResizableDirectMemory.h`]({MAIN}/cpp/Platform.Memory/FileMappedResizableDirectMemory.h):
- `Close()` is empty (see #88), so the file is never truncated to `UsedCapacity`. C# truncates it on dispose, so a reopened file differs between the two implementations.
- `MapFile(capacity)` ignores `capacity` and maps the whole file.
- `MapFile` returns early when `Pointer() != nullptr`, so a remap is skipped unless `UnmapFile` ran first.
- `OnReservedCapacityChanged` has no failure recovery: the C# twin of this bug is in the "failed resize leaves memory unmapped" issue.

## Proposed solution
Implement `Close()` according to the uniform on-disk format decision. Map exactly `capacity` bytes. Keep the old mapping when a resize fails. Add tests for reopening, using the same fixtures as C# and Rust.
""")

def main(out):
    done = json.load(open(out)) if os.path.exists(out) else {}
    for s in S:
        if s["key"] in done:
            continue
        cmd = ["gh", "issue", "create", "--repo", "linksplatform/Memory", "--title", s["title"], "--body", s["body"]]
        for l in s["labels"]:
            cmd += ["--label", l]
        url = subprocess.check_output(cmd, text=True).strip()
        num = int(url.rsplit("/", 1)[1])
        subprocess.check_call(["sh", os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "set-issue-type.sh"), "linksplatform/Memory", str(num), s["type"]])
        done[s["key"]] = {"number": num, "url": url, "title": s["title"], "type": s["type"], "labels": s["labels"]}
        json.dump(done, open(out, "w"), indent=2)
        print(s["key"], url, flush=True)

if __name__ == "__main__":
    if len(sys.argv) > 2 and sys.argv[2] == "--dry-run":
        for s in S: print(s["key"], "|", s["title"], "|", s["labels"], "|", s["type"])
        print(len(S), "issues")
    else:
        main(sys.argv[1])
