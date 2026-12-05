# PR #82 completion audit

Source: issue #42 and all its comments, PR #82's conversation, inline comments
and reviews, and the merged PR #139 audit. Read on 2026-12-04. The issue has
no required GitHub sub-issues. The original translation follow-ups identified
by #139 (#75, #88, #89, #90, #93, #116, #121, #132, #133) are preserved from
main. No new memory kinds from #11, #21, #22 or #48 are required by the C#
translation.

The latest PR feedback requires a complete repository-wide translation,
consistent documentation, increased regression coverage, and passing CI.
The previous description's deferred file implementations are unacceptable.

## Plan and acceptance evidence

| Requirement | Implementation plan | Verification |
| --- | --- | --- |
| Preserve all original translation work | Merge main with its maintained headers; remove obsolete standalone smoke test | Existing array, heap, concept, linkage, temporary mapping and file-array tests |
| Current C# capacity contracts | Typed capacity exceptions and TryGrow; preserve standard exception compatibility | Boundary tests without enormous allocations |
| Current C# heap behavior | Configurable alignment across copy, move, growth and shrinking | Alignment, zero-fill and rollback tests under sanitizers |
| IRawMemory / RawMemory | Typed initialized growth, slices, reserve, shrink and alias-safe append | Mirror C# semantics for heap and mapped backends, factory failure and alias relocation |
| SharedMemory | Scoped callbacks with reader/writer locking and recursion detection | Concurrent increments, callback failures, recursive calls and range checks |
| AsyncMemory (merged into main during this work) | Dedicated worker, owned backend, ordered requests, copied results, drain-before-disposal | Queue ordering, errors, thread affinity, dynamic flush/close, initialization and cleanup failures |
| Mapping abstractions | FileMapping, IMapper, native and mio backends with read-only views | Injected mapper failures, exact read-only lengths and unchanged file contents |
| File durability and sparse growth | Range/full flush, sync, optional close flushing, async and periodic flush, sparse Windows files | Unaligned ranges, cancellation, reopen persistence and backend counters |
| Optional mapping diagnostics | Disabled-by-default callback logging of operations and failures | Silent default and event capture tests |
| File arrays | Bulk span reads/writes and synchronized access | Bounds, partial elements, extension and concurrent disjoint ranges |
| Consistent package and docs | Public umbrella headers, API parity guide, runnable example and C++ release fragment | Compile example and headers, changelog check, documentation review |
| Mergeable reviewable PR | Preserve history, update title/body, inspect diff, push only prepared branch | Clean working tree, main ancestor, passing current-SHA CI, bot findings addressed |

## Validation protocol

Use small inputs, sequential compiler processes and existing test targets.
Save build and CI logs outside tracked sources. First compile the new
regression tests against the merged baseline to establish the missing API,
then run them and the existing C++ suite under ASan/UBSan after implementation.
Leave cross-platform builds and C#/Rust interoperability to existing CI.
For failures, list the five latest branch runs with timestamps and SHAs,
download every non-passing run's logs, inspect actual errors, and fix and
rerun before completion. Review applications are observed for up to 15
minutes after the final push/ready transition.

## Current source inventory

Audited against main commit `b5d61cc7881109ea44759d03fb11bc1fd4055263`,
including the subsequently merged C# asynchronous API. Each C# library source
has a C++ counterpart; platform and language services use native C++ equivalents.

| C# source(s) | C++ counterpart | Evidence |
| --- | --- | --- |
| IMemory, IDirectMemory, IArrayMemory, IResizableDirectMemory | Same interfaces and optional static concepts | ConceptsTests, ArrayMemoryTests, HeaderLinkageTests |
| ArrayMemory | ArrayMemory | ArrayMemoryTests |
| DirectMemoryAsArrayMemoryAdapter | DirectMemoryAsArrayMemoryAdapter | DirectMemoryAsArrayMemoryAdapterTests |
| ResizableDirectMemoryBase | ResizableDirectMemoryBase | Heap and temporary-file capacity, callback and overflow tests |
| HeapResizableDirectMemory | Default and configurable BasicHeapResizableDirectMemory aliases | Heap initialization, bounded failure, alignment/copy/move regression tests |
| CapacityOverflowException, CapacityBelowUsedException, OverGrowException, AllocationException | CapacityErrors.h | Boundary and bounded allocation tests; standard exception compatibility |
| IRawMemory, RawMemory, ResizableDirectMemoryExtensions | Same headers and AsRawMemory/AsReadOnlySpan helpers | Typed initialized and aliased growth, rollback, slices and closed-storage tests |
| SharedMemory | SharedMemory with scoped spans and standard shared/weak handles | Concurrent writers, ranged callbacks, recursion and callback errors |
| AsyncMemory | AsyncMemory with futures and an owned worker | Ordered requests, copied input/output, rejected requests, worker cleanup and error tests |
| FileMapping, IMapper | Same headers with RAII and native file handles | Injected mapper rollback and flush observations |
| MemoryMappedFileMapper, NativeMapper | mio/POSIX and native Windows/POSIX backends | Native mapped typed tests and cross-language fixture CI |
| FileMappedResizableDirectMemory | BasicFileMappedResizableDirectMemory | Persistence fixtures, read-only exact lengths, full/range flush, sync, async/periodic cancellation and errors |
| TemporaryFileMappedResizableDirectMemory | BasicTemporaryFileMappedResizableDirectMemory | Existing temporary ownership/move tests and no-explicit-flush regression |
| FileMappedMemoryLog | Optional FileMappedMemoryLog callback | Captured operation/failure events; disabled default |
| WindowsSparseFile | WindowsSparseFile | Native platform implementation exercised by mapped-file CI |
| FileArrayMemory | FileArrayMemory with synchronized single/bulk access | Dedicated regression executable and concurrent/bounds tests |

C++ uses RAII instead of .NET disposal/finalizers, `std::size_t` counts,
`std::span` instead of managed spans, futures/stop tokens instead of tasks and
cancellation tokens, and standard reader/writer locks. File errors retain
native system error codes. BenchmarkDotNet, .NET project files, assembly
metadata and managed test infrastructure remain language-specific tooling;
the translated library is covered by CTest, GoogleTest and sanitizer CI.
Existing APIs, optional interfaces, default heap object size, and file formats
are preserved. A C++ changelog fragment triggers the repository's next minor
release; package versions are generated by the existing release workflow.

## Verification results

The baseline could not compile the new regression cases because typed,
shared, asynchronous and mapping APIs and aligned heap construction were
missing. After implementation, the existing suite plus translation tests run
under ASan/UBSan with leak and allocation/deallocation mismatch detection.
The three deliberate allocation failure cases run separately with a 64 MiB
allocation ceiling and finite 128 MiB requests. No unbounded stress probes
are used. The file-array executable and the typed/shared example also pass.

The first cross-platform CI pass verified Linux, Windows and ARM macOS tests
and Conan/native NuGet packaging. Its sanitizer job exposed an omitted
example target; Intel macOS interoperability exposed the old default Xcode
standard library's missing stop-token support. Both were corrected, with the
shared setup selecting the installed Xcode 26.3. Codacy's example heading
finding follows the same narrow Markdown directive as existing examples.
The final current-commit CI results are linked from PR #82.

Windows lifecycle tests then exposed optional flush/close detection being
discarded inside nested factory lambdas. Backend-type helper functions keep
that detection outside the lambdas. The regression cases assert virtual
dispatch, worker affinity, both initialization/cleanup errors, and explicit
custom-backend callbacks. A final compatibility check also reproduced a path
validation regression: form-feed/vertical-tab-only paths reached file creation.
Restoring the original locale-based whitespace classification rejects those
paths before opening a file. All 16 focused cases pass locally under ASan/UBSan.

Finalization checklist: current-SHA CI, updated PR title/body, main ancestry,
clean tree, final diff inspection, ready transition, and review-app findings.
