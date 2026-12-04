# Issue #105 work plan

Objective: implement and verify every requirement in issue #105 in PR #178.
Issue #105 has no required sub-issues. #112 is already closed by merged PR #172;
#94 is the parent analysis issue, not a required implementation sub-issue.
The issue comment adds asynchronous allocation, access, and resizing.

## Requirements and verification

- Dedicated thread owns an IRawMemory<T>, with Channel requests and ValueTask replies.
  Verify thread affinity for factory, access, resize, flush, and disposal.
- Async allocation/mapping: create storage inside a worker-thread factory.
  Verify a blocked factory does not block the caller and failures propagate.
- ReadAsync(start, count), WriteAsync(start, ReadOnlyMemory<T>), GrowAsync,
  FlushAsync; include length and resizing/reservation operations matching RawMemory.
  Verify contents, initialized growth, ranges, overflow, and mapped persistence.
- IAsyncDisposable: stop accepting requests, drain accepted requests, release
  storage exactly once on its owner thread. Verify races and failure propagation.
- Compare sync and dedicated-thread APIs with BenchmarkDotNet. Replace Task.Run
  placeholders in existing growth, random-read, and persistence workloads; include
  matching read/write/resize/flush scenarios and CI artifacts.
- Document ownership, ordering, borrowed write buffers, and flush semantics.
- Add a minor C# changelog fragment as the existing release trigger.

## Workflow

1. Read issue/comments, related merged PRs, source, tests, and CI. [complete]
2. Implement API, tests, benchmarks, documentation, release fragment. [complete]
3. Run focused local checks; leave full multi-platform builds to existing CI. [in progress]
4. Commit atomic steps, push only issue-105-e9c9418d90a3, update PR #178.
5. Verify latest main is merged, inspect final diff, pass current-SHA CI, mark ready.
6. Wait for automated reviews, address findings, and verify a clean tree.

## CI investigation protocol

List five recent branch runs with timestamps and SHAs, compare with the current
commit, preserve every non-passing run under ci-logs, read the logs, and report
specific errors with log line numbers. Recheck all three PR comment types and
review threads after pushing/marking ready.

## Local verification

- Installed the pinned .NET 11.0.100 SDK in /tmp without changing repository SDK settings.
- All 10 focused AsyncMemory test cases passed on .NET 11, including managed and
  native file mappings, heap and temporary storage, queue draining, and failures.
- The library and tests compile with ContinuousIntegrationBuild=true (warnings
  as errors). Factories have a narrowly justified CA1000 suppression, matching
  existing SuppressMessage usage. Test timeouts cooperate with xUnit cancellation.
- The dotnet test frontend forwards -m:1 to the test executable, so the focused
  command uses a single framework without that build flag.
