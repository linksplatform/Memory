<!-- markdownlint-disable-next-line MD043 -->
# Issue #105 work plan

Objective: implement and verify every requirement in issue #105 in PR #178.
Issue #105 has no required sub-issues. #112 is already closed by merged PR #172;
Issue #94 is the parent analysis issue, not a required implementation sub-issue.
The issue comment adds asynchronous allocation, access, and resizing.

## Requirements and verification

- Dedicated thread owns an `IRawMemory<T>`, with channel requests and
  `ValueTask` replies.
  Verify thread affinity for factory, access, resize, flush, and disposal.
- Async allocation/mapping: create storage inside a worker-thread factory.
  Verify a blocked factory does not block the caller and failures propagate.
- `ReadAsync(start, count)`, `WriteAsync(start, ReadOnlyMemory<T>)`,
  `GrowAsync`, `FlushAsync`; include length and reservation operations.
  Verify contents, initialized growth, ranges, overflow, and mapped persistence.
- IAsyncDisposable: stop accepting requests, drain accepted requests, release
  storage once on its owner thread. Verify races and failure propagation.
- Compare sync and dedicated-thread APIs with BenchmarkDotNet. Replace Task.Run
  placeholders in existing growth, random-read, and persistence workloads.
  Include matching read/write/resize/flush scenarios and CI artifacts.
- Document ownership, ordering, borrowed write buffers, and flush semantics.
- Add a minor C# changelog fragment as the existing release trigger.

## Workflow

1. Read issue/comments, related merged PRs, source, tests, and CI. [complete]
2. Implement API, tests, benchmarks, documentation, release fragment. [complete]
3. Run focused local checks; leave full multi-platform builds to CI. [complete]
4. Commit atomic steps, push the prepared branch, update PR #178. [complete]
5. Verify latest main, final diff, current-SHA CI, and readiness. [in progress]
6. Wait for automated reviews and verify a clean tree. [in progress]

## CI investigation protocol

List five recent branch runs with timestamps and SHAs, compare with the current
commit, preserve every non-passing run under ci-logs, read the logs, and report
specific errors with log line numbers. Recheck all three PR comment types and
review threads after pushing/marking ready.

## Local verification

- Installed the pinned .NET 11.0.100 SDK in /tmp without changing repository
  SDK settings.
- All 10 focused AsyncMemory test cases passed on .NET 11, including managed and
  native file mappings, heap and temporary storage, queue draining, and errors.
- The library and tests compile with ContinuousIntegrationBuild=true (warnings
  as errors). Factories have a narrowly justified CA1000 suppression, matching
  existing SuppressMessage usage. Test timeouts support xUnit cancellation.
- The dotnet test frontend forwards -m:1 to the test executable, so the focused
  command uses a single framework without that build flag.

## Hosted review

- The first benchmark smoke run passed all 94 cases. Linux tests, package
  verification, and documentation also passed on commit 603665a.
- Codacy reported seven Markdown formatting issues and three requests for
  overloads instead of optional parameters. Its full issue response is saved
  locally in ci-logs/codacy-issues-603665a.json. All ten findings are addressed
  by formatting the documentation and adding explicit factory/growth/resize
  overloads. The behavior and benchmark workloads remain the same.
- The PR is ready for review. Hosted matrix tests and measured benchmarks
  are being checked before completing the issue.
