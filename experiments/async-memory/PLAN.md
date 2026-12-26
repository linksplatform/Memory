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
5. Merge latest main, review the final diff, and mark the PR ready. [complete]
6. Track live CI and reviews in [PR #178][pr], resolving every finding before
   completion. The native goal remains active until these checks pass.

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
- Codacy passed with zero findings on baf0aa8. The PR is ready for review.
- The updated smoke run passed all 94 cases on baf0aa8, with eight complete
  JSON reports. The [measured run][measurements] passed all 94 cases with
  15 measured iterations each. Its source predates the explicit overloads;
  the operation bodies and workloads are unchanged by that follow-up.
- For 1,000 elements, mean copied-read time was 544 ns synchronously and
  3.91 microseconds asynchronously. Copy writes were 97 ns versus 3.54
  microseconds. These warm-cache measurements show dispatch overhead;
  dedicated-thread access keeps blocking work off the awaiting caller.
- Merged main through 165e23e, including the independent SharedMemory API.
  Recheck the focused tests and full hosted checks on the combined commit.
  Superseded queued C# and interoperability runs were canceled to avoid
  duplicate work. Their completed job logs are retained under ci-logs.

[pr]: https://github.com/linksplatform/Memory/pull/178
[measurements]: https://github.com/linksplatform/Memory/actions/runs/47396186897

## CI repair follow-up

- [complete] Reread issue #105, its comment, the sub-issue inventory (empty),
  and every PR conversation, inline comment, and review (no review findings).
- [complete] Fetch main and verify 165e23e is already merged into this branch.
- [complete] Preserve failed-run metadata, annotations, and available logs in
  ci-logs. The macOS Rust job has no steps or runner assignment. Its annotations
  report failure to acquire a hosted runner and macOS ARM64 capacity constraints.
- [complete] Use the supported macos-15-intel pool for interoperability and
  C# jobs, retaining all operating-system matrices and test commands.
- [complete] Make the protected-main release error give the exact App setup and
  retry instructions. Keep release preparation skipped on pull requests.
- [complete] Run focused workflow/release checks and commit atomic fixes. The
  protected-main regression failed before the diagnostic change for both
  packages; all five release tests pass afterward. Workflow trigger and comment
  checks pass. Actionlint passes for both edited workflows with only its known
  lack of support for the existing concurrency.queue field excluded.
- [in progress] Push only the prepared
  branch, update PR #178, and mark it ready.
- [pending] Verify passing hosted checks on the final SHA, wait for automated
  review, address findings, and confirm the final diff and clean working tree.
