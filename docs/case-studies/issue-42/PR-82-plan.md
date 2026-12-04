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

Implementation and final verification results will be recorded here.
