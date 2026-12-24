<!-- markdownlint-disable-next-line MD043 -->
# Automatic growth on memory access

[Issue #129](https://github.com/linksplatform/Memory/issues/129) asks whether
a pointer fault can grow a resizable block. A fault tells the system which
address a CPU instruction tried to access. The address alone cannot establish
which allocation the caller meant or whether the access was intentional. An
address past one allocation may already belong to another, in which case
the access might succeed without a fault. A stable address therefore needs
an address range acquired in advance. Access beyond it needs a bounds check
and an explicit resize through the existing resizable-memory API, which can
return a different address.

[C#](../csharp/README.md#demand-paged-memory) and
[C++](../cpp/README.md#demand-paged-memory) expose the bounded form as
`DemandPagedMemory`. It owns a private, volatile byte region of fixed
capacity. The caller chooses a ceiling and requests byte ranges without
tracking a separate used length or resizing at each access. Pages are
initially zero and filled as needed. The public range checks enforce the
exact byte limit, including when the OS rounds its mapping up to a page.
Keep raw pointers within the acquired range and its lifetime.
[Issue #11](https://github.com/linksplatform/Memory/issues/11) tracks the
separate resizable virtual-memory backend.

## Automatic reclamation and disk growth

A raw store of zero to an already writable page usually generates no fault.
Even a write notification would not establish whether other bytes on that
page still hold data. A reference can also outlive the operation that
produced it. The safe point to inspect and discard pages is when the last
borrower finishes. `DynamicMemory.Access` supplies this boundary in both
languages. Use the span's indexer for a byte reference, or `fixed` in C#
and `data()` in C++ for a pointer. Keep both inside the synchronous callback.
Nested access is rejected. Serialize access and destruction in C++. In C#
the owner serializes calls and defers release until the callback returns.

- **RAM.** The owner reserves inaccessible pages and commits only the
  page-aligned window containing the request, using the same native
  reservation as resizable virtual memory. After the callback, even on an
  exception, it checks each whole affected page, including bytes just outside
  the requested span. Nonzero pages retain edits. All-zero pages return to
  the reserved state via Windows decommit or a fresh inaccessible anonymous
  mapping at the owned address. The next access makes them writable again.
  A one-byte edit can cost a full page scan. Batch nearby edits when possible.
- **File.** Supply a path to create or reopen an exclusively owned raw file.
  A temporary window at the same virtual offset loads existing bytes and
  supplies zeros beyond EOF. Successful callbacks write back through the
  last changed extent and release the window. A distant nonzero byte grows
  the file. Clearing its last value scans backward in 4 KiB chunks to the
  preceding nonzero byte and truncates there, including to length zero.
  This can cost a scan of the entire file. Gaps can be sparse where supported.
  Clearing an interior range preserves subsequent offsets and does not
  guarantee physical hole punching. A throwing callback skips writeback.
  I/O failures can leave partial changes. Use the existing mapped-file
  durability tools for explicit synchronization.

The reservation itself stays fixed. The callback design allows disk length
to change without moving a live pointer or keeping an oversized file mapping.
For hot loops where the scan or copy would dominate, use `DemandPagedMemory`
or manage commitment and shrinking explicitly with
`VirtualResizableDirectMemory`.

## Platform behavior

- **Windows.** `VirtualAlloc(MEM_RESERVE)` acquires the address range.
  Checked access calls `MEM_COMMIT` for the pages intersecting the requested
  bytes. The kernel supplies physical backing when the pages are touched.
  [Windows VirtualAlloc][virtual-alloc]
- **Linux.** A private anonymous writable `mmap` acquires the range, and the
  kernel supplies zero-filled pages on first touch. The process's overcommit
  policy governs accounting and may charge the whole mapping.
  [POSIX mmap][mmap] · [Linux overcommit accounting][overcommit]
- **macOS.** A private anonymous writable `mmap` acquires the range, and the
  VM system handles demand-zero faults on first touch.
  [Apple virtual memory][apple-vm]

Windows needs the range request before a pointer touches a reserved page.
A commit failure is reported before exposing the new span, and already
committed pages remain usable. Request the range you plan to use and reuse
the span within its lifetime, since each nonempty request on Windows calls
the kernel. Requesting the entire capacity at once charges Windows commit
for it. Physical page residency is subject to OS memory pressure. On Linux
and macOS, the range is writable from creation and the OS can defer the
cost of finding and zeroing physical pages until they are used. Successful
mapping is governed by address-space and memory limits. Under memory
pressure the OS may terminate the process on a later access.

## Fault handling options

- **Windows native structured exceptions and vectored handlers.** A native
  `__try` filter can commit a reserved page and retry a faulting instruction
  inside that scope, as demonstrated by Microsoft. A process-wide vectored
  handler would need to distinguish data access from execution and unrelated
  faults, keep registration synchronized with disposal, and handle failures
  without repeated faults. Microsoft advises against memory allocation and
  synchronization in vectored callbacks. `PAGE_GUARD` is a one-shot
  notification and works on committed pages. Checked range access avoids
  relying on process-wide fault recovery for Windows commit.
  [Native commit example][native-seh] · [Vectored callback][veh] ·
  [Guard pages][guard]
- **POSIX protection and signals.** `mmap(PROT_NONE)` followed by
  `mprotect` makes explicit page-by-page protection changes possible.
  Catching synchronous `SIGSEGV` to call `mprotect` from the handler relies
  on platform-specific guarantees. POSIX leaves normal return from this kind
  of handler undefined and omits `mprotect` from its async-signal-safe list.
  Kernel demand paging handles the anonymous zero-fill case and leaves signal
  behavior to the process.
  [POSIX mprotect][mprotect] · [POSIX signal handling][signals]
- **Linux userfaultfd.** Missing-mode registration can direct faults on an
  owned range to a pager thread, which receives events and resolves them with
  `UFFDIO_ZEROPAGE` or `UFFDIO_COPY`. It requires Linux kernel and
  deployment support for the API, and the faulting thread waits for the
  pager. A custom pager must account for its own failures and coordinate
  unregistering the range with outstanding faults. A user-mode descriptor
  covers user-mode faults. Kernel-originated access has separate rules.
  This is useful for supplying custom page contents. The ordinary anonymous
  mapping already supplies zero-filled pages without the userspace
  notification and wakeup.
  [Linux userfaultfd documentation][userfaultfd]
- **.NET.** Modern .NET treats native access violations from a corrupted
  process state as non-recoverable. The C# API acquires the native mapping
  and validates bounds before making the span available, so normal access
  runs without a managed exception handler for pointer faults.
  [Access violation behavior in .NET][dotnet-av]

## Verification

The C# and C++ tests cover unaligned ranges crossing a page boundary,
initial zero values, stable addresses, retained writes, and rejection of
out-of-range requests. The Windows C++ test observes reserved and committed
state with `VirtualQuery`. The Linux C++ test uses `mincore` to verify
that acquiring a span leaves its pages nonresident and a write makes the
touched page resident. C# holds the mapping alive for each callback and
tests disposal during a callback.

The dynamic tests clear a page beside live data, reacquire the same
address, reopen a file after a distant write and verify its actual length
after clearing values. C++ checks page release with `mincore` on Linux
and `VirtualQuery` on Windows.

The [bounded Linux experiment](../experiments/demand-paged-memory/README.md)
measured a 4 MiB region with 0 resident pages before writing and 128
resident pages after writing to 128 distinct pages. Its first pass took
419 µs and the repeat took 1 µs in one run. These figures illustrate first
touch overhead on one system. Page size, OS policy, workload, and current
memory pressure affect results.

[virtual-alloc]: https://learn.microsoft.com/windows/win32/api/memoryapi/nf-memoryapi-virtualalloc
[mmap]: https://pubs.opengroup.org/onlinepubs/9799919799/functions/mmap.html
[overcommit]: https://docs.kernel.org/mm/overcommit-accounting.html
[apple-vm]: https://developer.apple.com/library/archive/documentation/Performance/Conceptual/ManagingMemory/Articles/AboutMemory.html
[native-seh]: https://learn.microsoft.com/windows/win32/memory/reserving-and-committing-memory
[veh]: https://learn.microsoft.com/windows/win32/api/winnt/nc-winnt-pvectored_exception_handler
[guard]: https://learn.microsoft.com/windows/win32/memory/creating-guard-pages
[mprotect]: https://pubs.opengroup.org/onlinepubs/9799919799/functions/mprotect.html
[signals]: https://pubs.opengroup.org/onlinepubs/9799919799/functions/V2_chap02.html
[userfaultfd]: https://docs.kernel.org/admin-guide/mm/userfaultfd.html
[dotnet-av]: https://learn.microsoft.com/dotnet/api/system.accessviolationexception
