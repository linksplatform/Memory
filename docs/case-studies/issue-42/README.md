# Case study: issue #42, "Translate the code from C# to C++"

Issue: [#42](https://github.com/linksplatform/Memory/issues/42) ·
Pull request: [#139](https://github.com/linksplatform/Memory/pull/139)

This records the original translation audit. The [PR #82 completion audit](PR-82-plan.md)
inventories the current C# APIs and their C++ implementation and verification.

## 1. Summary

Issue #42 asks for a C++ translation of the C# `Platform.Memory` library. The
issue body has no further detail beyond a reward note. Earlier work brought
most of the library across, but by the time of pull request #139:

- the array-memory part of the C++ library still did not follow the C# contract;
- `HeapResizableDirectMemory` had memory-safety bugs;
- several translation follow-ups (#89, #90, #121, #132, #133, and others) were open;
- pull request #82, which fixed part of this, was never merged;
- pull request #139 itself was in conflict with `main`. Its only contribution
  was a second copy of `FileMappedResizableDirectMemory` (in `cpp/include` and
  `cpp/src`) that no CMake target built.

The maintainer asked (in [the pull request comment](https://github.com/linksplatform/Memory/pull/139#issuecomment-7388463540)
of 2026-12-03) to:

- review every contributed change for security, quality and correctness;
- apply everything from pull request #82;
- make #139 fully mergeable;
- collect the data and write this case study, with requirements and a plan for each.

This document records the evidence, the requirements, and what was done for each.

## 2. Data collected

All raw data is in [`data/`](data). It was downloaded with `gh` on 2026-12-03.

| File | Content |
| --- | --- |
| `issue-42.json`, `issue-42-comments.json`, `issue-42-timeline.txt` | The issue, its comments and its cross-reference timeline |
| `pr-139.json`, `pr-139-comments.json`, `pr-139-review-comments.json`, `pr-139-reviews.json` | This pull request and its conversation (no inline reviews existed) |
| `pr-82.json`, `pr-82.diff` | The earlier, unmerged translation pull request whose changes had to be applied |
| `pr-68.json` | The first, partial translation (merged 2022-06-07) |
| `issue-{11,21,22,48,75,88,89,90,93,116,121,132,133}.json` | Open issues labelled `cpp` or created from translation TODOs |
| `cpp-issues.txt` | All C++-related issues with their state on 2026-12-03 |

## 3. Timeline

| Date | Event |
| --- | --- |
| 2019-07 to 2019-09 | Feature ideas #11, #21, #22 opened (new memory kinds, not translation) |
| 2020-07-22 | konard opens #42 (labels `enhancement`, `help wanted`, `good first issue`, `reward`, `cpp`) |
| 2021-09-25 | uselessgoddess opens PR #68 "Translation to C++" |
| 2022-05-18, 2022-07-18 | uselessgoddess asks for review of #68 on #42 |
| 2022-06-07 | PR #68 is merged. It is a partial, mostly mechanical translation with commented-out C# code and TODOs |
| 2022-08-14 | #75 asks for optional static polymorphism instead of mandatory interface inheritance |
| 2025-09-13 | konard opens PR #82 "Complete C# to C++ code translation". It is still unmerged |
| 2025-09-14 | #88, #89, #90 are created from TODOs left in the C++ code |
| 2026-10-29 | #92 (malloc/delete mismatch) and #93 (zero-fill underflow) are reported |
| 2026-11-29 | #94 ("catch up with mem-rs") spawns #96 to #133, including #116, #121, #132, #133 |
| 2026-11-30 | rhys-mor opens PR #139 |
| 2026-12-03 | PRs #136, #138, #140 to #143, #147, #148, #154, #157 are merged into `main` and fix most mapped-file and CI issues. PR #154 fixes the C# array contract (`Size` in bytes, `Length` in elements). PR #137 (fix for #93) stays open |
| 2026-12-03 | The maintainer asks for this review of #139 and a full completion |

## 4. Requirements

R1 to R8 come from the maintainer's comment and the issue. R9 to R17 are the
open translation issues that #42 depends on: their TODOs and commented-out C#
were left by the translation itself.

| # | Requirement | Source |
| --- | --- | --- |
| R1 | Every C# type has a working, idiomatic C++ counterpart with the same behaviour | #42 |
| R2 | Review all changes contributed in #139 for security, quality and correctness | PR comment |
| R3 | Apply all changes from PR #82 | PR comment |
| R4 | Make #139 fully mergeable: no conflicts, CI passes, version bump for release | PR comment |
| R5 | Collect issue data in `docs/case-studies/issue-42` | PR comment |
| R6 | Deep case-study analysis, including online research | PR comment |
| R7 | List every requirement and give a solution plan for each | PR comment |
| R8 | Do everything in this single pull request | PR comment |
| R9 | #121: heap copy constructor writes through `nullptr` and stores a bad pointer | sub-issue |
| R10 | #93: heap zero-fill underflows when shrinking | sub-issue |
| R11 | #89: const `operator[]` (const-correct reads) in `IArrayMemory` | sub-issue |
| R12 | #90: "modernize Ranges usage" in `ResizableDirectMemoryBase` | sub-issue |
| R13 | #132: express `where TElement : struct` in C++ | sub-issue |
| R14 | #133: `ObjectName` equivalent for the memory classes | sub-issue |
| R15 | #88: evaluate an rvalue friend for `FileMappedResizableDirectMemory::Close()` | sub-issue |
| R16 | #75: optional static polymorphism instead of mandatory interface inheritance | sub-issue |
| R17 | #116: C++ CI must run on every pull request update | sub-issue |

## 5. Analysis, plan and outcome per requirement

### R1: C# ↔ C++ parity

The 11 C# source files map 1:1 to C++ headers:

| C# | C++ | Notes |
| --- | --- | --- |
| `IMemory` | `IMemory.h` | `Size()` in bytes; now `const` |
| `IDirectMemory` | `IDirectMemory.h` | `Pointer()` and its `const` version |
| `IResizableDirectMemory` | `IResizableDirectMemory.h` | Getter and setter overloads replace C# properties |
| `IArrayMemory<T>` | `IArrayMemory.h` | `Length()`, `Get`, `Set`, checked `operator[]` (the C# indexer) |
| `ArrayMemory<T>` | `ArrayMemory.h` | `std::vector` storage |
| `DirectMemoryAsArrayMemoryAdapter<T>` | `DirectMemoryAsArrayMemoryAdapter.h` | See the divergences below |
| `FileArrayMemory<T>` | `FileArrayMemory.h` | `Set` may extend the file, like C# |
| `ResizableDirectMemoryBase` | `ResizableDirectMemoryBase.h` | Argument checks throw `std::invalid_argument` |
| `HeapResizableDirectMemory` | `HeapResizableDirectMemory.h` | Deep copy and move added |
| `FileMappedResizableDirectMemory` | `FileMappedResizableDirectMemory.h` | Fixed on `main` by #136 to #148 |
| `TemporaryFileMappedResizableDirectMemory` | `TemporaryFileMappedResizableDirectMemory.h` | Secure temporary file (fixed on `main`) |

The work in this pull request:

- `Size()` reports bytes for every array memory and `Length()` reports
  complete elements, as in C# after PR #154.
- `Get` throws `std::out_of_range` (C#: `ArgumentOutOfRangeException`) when
  `index >= Length()`.
- The C# test `ArrayMemoryTests.cs` is mirrored in `ArrayMemoryTests.cpp`.

Documented, intentional divergences (also in `cpp/README.md`):

- **The adapter does not own the wrapped memory.** The C# adapter disposes it.
  In C++, ownership is expressed by the caller holding the memory object, and
  the adapter stores a reference. This avoids a double owner, since the C#
  pattern relies on garbage collection plus `Dispose`.
- **The adapter's `Set` is bounds-checked.** The C# setter is unchecked.
  Unchecked access is still available through the concrete `operator[]`,
  matching `std::vector` (`operator[]` unchecked, `at`/`Get` checked).

### R2: Review of the contributed changes

Findings in #139 before this work:

1. Its commits added `cpp/include/FileMappedResizableDirectMemory.hpp` and
   `cpp/src/FileMappedResizableDirectMemory.cpp`. These were a second
   implementation that no CMake target compiled or tested, so CI could never
   catch bugs in it.
2. It also replaced the Rust fixture in `examples/mapped-file-interop/README.md`
   with this unbuilt C++ class. That broke the documented interoperability check.
3. The maintained class in `cpp/Platform.Memory` was fixed on `main` in the
   meantime by #136 to #148, and the branch conflicted with it.

Resolution: merge `main` and keep its files (commit `522ce5a`). The unbuilt
copy was dropped, so the repository has one implementation, covered by tests,
sanitizers and the Rust/C# interop check.

Security and correctness issues found in the remaining C++ code, and fixed here:

| Problem | Evidence | Fix |
| --- | --- | --- |
| `HeapResizableDirectMemory` copy wrote through a null pointer, and copy assignment double-freed (#121) | `experiments/heap-copy-asan/run.sh`: against `cpp_0.3.1`, UBSan reports `runtime error: store to null pointer` and ASan reports `attempting double-free` | Deep copy, copy-and-swap assignment, `noexcept` move |
| Heap zero-fill length underflow when shrinking (#93) | PR #137 | Merged PR #137 (memset only the growth) |
| `PropertySetup`'s `reinterpret_cast` to the enclosing class in the adapter was undefined behaviour (the member is not pointer-interconvertible with the class) | CWG2535, P3407 | Removed; `operator[]` returns a reference and `Get`/`Set` copy with `std::memcpy` |
| The adapter accepted non-trivially-copyable element types and copied them as bytes | — | `requires std::is_trivially_copyable_v<TElement>` (#132) |
| Adapter and file reads past the end were unchecked or read stale bytes | Tests `UsesCurrentElementLengthAndChecksReads` and `RejectUnrepresentableAndIncompleteReads` | Checked `Get` against the current `Length()` |

The insecure `tmpnam` temporary file (CWE-377, #122) was already fixed on
`main`. The merge keeps that fix.

### R3: Apply PR #82

| Change in #82 | Status |
| --- | --- |
| `HeapResizableDirectMemory` destructor uses `std::free` instead of `delete` | Already on `main` (#92) |
| Remove `Platform.Collections`, `Platform.Ranges` and `Platform.Exceptions` dependencies; plain `std::invalid_argument` checks | Already on `main`; the constructor check of the adapter is applied here with the C# message |
| Replace the adapter's `PropertySetup` proxy with `TElement& operator[]` and `const TElement& operator[] const` | Applied |
| Pure-virtual `TElement& operator[]` in `IArrayMemory` | Adapted. `FileArrayMemory` cannot return `TElement&` because elements live in a file, so the interface uses `Get`/`Set` plus a checked `operator[]` that returns a value (const) or a proxy (non-const). The concrete classes keep reference-returning `operator[]` |
| `Platform.Memory.h` stub `Ranges` namespace and commented-out file headers | Not applied. `main` removed the dependency properly and builds the file headers |
| `cpp/simple_test.cpp` | Converted to gtest: `ArrayMemory.SubscriptReturnsReferencesToElements` and `DirectMemoryAsArrayMemoryAdapter.SharesTheWrappedBlock` |

### R4: Mergeability

- `main` is merged in. The branch has no conflicts.
- The C++ package version is bumped to 0.4.0, with release notes in the nuspec.
  The bump is major-ish (0.3.2 → 0.4.0) because `Size()` semantics and the
  `const` signatures are breaking.
- All tests pass locally with g++ 13 and clang 18 under
  `-fsanitize=address,undefined`. CI runs the same tests on Ubuntu and Windows.

### R5 to R8

This folder holds the data (R5) and this analysis (R6, R7). Everything is
done in pull request #139 (R8).

### R9: #121, heap copy

C# has no copy, but C++ generates one implicitly, and the existing one was
wrong. Plan and result:

- The copy reserves the same capacity and copies the used bytes. Copying an
  empty reservation is valid.
- Assignment takes its argument by value and swaps, so a failed allocation
  leaves the target unchanged.
- The move constructor and move assignment are `noexcept`. A moved-from object
  is empty but still usable.

Tests:

- `CopyConstructorCopiesUsedBytesIntoIndependentBlock`
- `CopyOfEmptyReservationIsEmpty`
- `CopyAssignmentReplacesContentsWithoutSharingBlock`
- `MoveTransfersOwnershipAndLeavesSourceEmpty`
- `static_assert`s that the type is nothrow-movable

Reproduction: `experiments/heap-copy-asan/run.sh`.

### R10: #93, zero-fill when shrinking

Merged PR #137 (commit `232d494`):

- `realloc` keeps the old block on failure and throws `std::bad_alloc`.
- Only newly reserved bytes are zeroed.
- Shrinking to 0 frees the block.

### R11: #89, const `operator[]`

- `IMemory::Size`, `IArrayMemory::Length` and `IArrayMemory::Get` are `const`.
- The interface has `TElement operator[](std::size_t) const`, which calls `Get`.
- The non-`const` `operator[]` returns a `Reference` proxy that reads through
  `Get` and writes through `Set`. This keeps the interface usable for file
  storage, where a real reference cannot exist.
- `FileArrayMemory` gains a `const operator[]`. Its stream is `mutable`, since
  reading moves the stream position.

Tests: `SupportsSubscriptAndConstReadsThroughInterface` (for `ArrayMemory` and
the adapter) and `ReadThroughConstInterface` (file).

### R12: #90, Ranges usage

The TODO and the `Platform.Ranges` dependency are gone. On `main`, the
capacity setters throw `std::invalid_argument`, with the same bounds as C#
(`ReservedCapacity >= UsedCapacity`, `UsedCapacity <= ReservedCapacity`).
`ResizableDirectMemoryBase.RejectsInvalidCapacities` tests this. With no Ranges
API left to modernize, the issue is resolved.

### R13: #132, `where TElement : struct`

C# `struct` means a value type that can be copied as bytes. The matching C++
property for byte-wise storage is `std::is_trivially_copyable`. The
partial specializations of `FileArrayMemory` and
`DirectMemoryAsArrayMemoryAdapter` are declared with
`requires std::is_trivially_copyable_v<TElement>`. Other types select the
undefined primary template and do not compile.

The compile-time tests check the result with a concept:
`requires { sizeof(FileArrayMemory<T>); }` is true for `std::uint64_t` and
`std::array<std::byte, 3>`, and false for `std::string`.

`ArrayMemory` stays unconstrained, as it is in C#. It stores real `T` objects
in a `std::vector`, so any `T` is fine (`StoresNonTrivialElements`).

### R14: #133, `ObjectName`

C# uses `DisposableBase.ObjectName` in exception messages. In C++ this is a
`std::string ObjectName() const` member, written with `std::format` and using
the C# texts:

| Class | Text |
| --- | --- |
| `DirectMemoryAsArrayMemoryAdapter` | `Array as memory block at '{Pointer}' address.` |
| `FileArrayMemory` | `File stored memory block at '{path}' path.` |
| `FileMappedResizableDirectMemory` | `File stored memory block at '{Path}' path.` (virtual) |
| `HeapResizableDirectMemory` | `Heap stored memory block at {Pointer} address.` |
| `TemporaryFileMappedResizableDirectMemory` | `Temporary file stored memory block at '{Path}' path.` (override) |

These descriptions are used in error messages:

- every I/O error of `FileArrayMemory`;
- "Cannot resize a closed mapped file";
- the reserved-capacity `length_error`.

Tests: `DescribesItselfWithObjectName` (heap, adapter, mapped files, including
the closed-file error) and `DescribeFileWithObjectName` / `RejectInvalidPath`
(file array).

### R15: #88, rvalue friend for `Close()`

When #88 was filed, `Close()` was an empty stub. `main` now implements it:

- it flushes the view;
- it truncates the file to `UsedCapacity`;
- it closes the handle;
- it is idempotent;
- the destructor calls it.

An rvalue-consuming friend (`Close(std::move(memory))`) would not end the
object's lifetime, because C++ has no destructive move. The moved-from object
would still exist and still run its destructor, so it gives no extra safety
over an idempotent member. Callers who want scoped closing already have it
through the destructor.

Decision: keep the member `Close()`. The evaluation the issue asked for is
complete.

### R16: #75, optional static polymorphism

The maintainer's note on #75 marks the `: public IArrayMemory<TElement>`
inheritance in `ArrayMemory.h` and says "use static polymorphism". Dropping the
interfaces would break dynamic use and C# parity, so this pull request makes
static polymorphism *optional*, in the style of
[Platform.Interfaces](https://github.com/linksplatform/Interfaces/tree/main/cpp/Platform.Interfaces)
(`CArray`, `CSetter`, ...). The new concepts are `CMemory`, `CDirectMemory`,
`CResizableDirectMemory` and `CArrayMemory<T, TElement>`:

- Generic code constrained by them calls members directly, with no virtual dispatch.
- A type that does not derive from any interface satisfies them (`PlainArrayMemory` in the tests).
- Every library class satisfies them, and so do the interfaces themselves. One
  template therefore serves both static and dynamic use.
- `Platform.Data.Doublets` already takes `TMemory` as a template parameter, so
  it can constrain it with `CResizableDirectMemory`.

Tests: `ConceptsTests.cpp`.

### R17: #116, CI triggers

`main` already runs `cpp-test.yml` on `pull_request` `opened`, `edited`,
`synchronize` and `reopened`, and on pushes to `main`. It also calls
`cpp-sanitizers.yml` (ASan and UBSan with clang). This pull request's CI runs
show the workflows triggering on `synchronize`.

Pull request #146 later removed the `types` list from `cpp-test.yml`, so it
runs on GitHub's default `opened`, `synchronize` and `reopened` activity and no
longer reruns when only a description is edited. The `Workflow triggers`
workflow runs `scripts/check-workflow-triggers.sh`, which fails if any workflow
restricts its `pull_request` activity types again.

## 6. Out of scope

These open issues ask for new features that do not exist in C#. They are not
part of the translation and stay open:

- #11 `VirtualResizableDirectMemory`
- #21 `DistributedDirectMemory`
- #22 conversion of `IArrayMemory` into `IDirectMemory`
- #48 non-resizable memories

## 7. Online research

- Implicit object creation by `malloc`, `realloc` and `memcpy`, which makes
  byte-wise element access defined behaviour:
  [P0593R6](https://www.open-std.org/jtc1/sc22/WG21/docs/papers/2020/p0593r6.html),
  [P2590R1 `start_lifetime_as`](https://www.open-std.org/jtc1/sc22/wg21/docs/papers/2022/p2590r1.pdf).
- `realloc` leaves the original block valid on failure, so the result must not
  overwrite the only pointer before the null check:
  [cppreference `realloc`](https://cppreference.net/cpp/memory/c/realloc.html),
  [MSVC warning C6308](https://learn.microsoft.com/en-us/cpp/code-quality/c6308?view=msvc-170).
- Copy-and-swap for strong exception safety:
  [More C++ Idioms](https://en.wikibooks.org/wiki/More_C%2B%2B_Idioms/Copy-and-swap),
  [Modernes C++](https://www.modernescpp.com/index.php/the-copy-and-swap-idiom).
- Why the `PropertySetup` cast was undefined: a member subobject is not
  pointer-interconvertible with its enclosing class unless the class is
  standard-layout and the member is first.
  [CWG2535](https://cplusplus.github.io/CWG/issues/2535.html),
  [P3407](https://open-std.org/JTC1/SC22/WG21/docs/papers/2025/p3407r1.html).
- Insecure temporary files: [CWE-377](https://cwe.mitre.org/data/definitions/377.html).
- Concept naming and the opt-in polymorphism style: Platform.Interfaces
  `CArray.h` and `Polymorph.h`.

## 8. Verification

```sh
# Unit tests (g++ or clang++, both sanitizers)
g++ -std=c++23 -Wall -Wextra -fsanitize=address,undefined -I cpp/Platform.Memory \
    -I <mio>/include -I <GSL>/include cpp/Platform.Memory.Tests/AllTests.cpp \
    cpp/Platform.Memory.Tests/HeaderLinkageTests.cpp -lgtest -lgtest_main -pthread
# File array regression
g++ -std=c++23 -fsanitize=address,undefined -I cpp/Platform.Memory \
    cpp/Platform.Memory.Tests/FileArrayMemory/FileArrayMemoryTests.cpp
# Heap copy bug before/after
experiments/heap-copy-asan/run.sh
```

CI runs the same tests through CMake and Conan on Ubuntu and Windows, plus
sanitizers, the file array regression and the mapped-file interop check.
