<!-- markdownlint-disable-next-line MD043 -->
# Shared-memory exclusion regression

The issue occurs when a resize moves storage while another thread holds a
span. `SharedMemoryTests` holds a read callback open and attempts each of the
12 mutation paths on a second thread. Each mutation must wait for the read
callback to finish.

This probe temporarily removes the wrapper's write locking and runs only
those exclusion tests against managed storage. That reproduces the race
without dangling native pointers. All 12 cases must fail on each target
framework. A shell trap restores
the original source; rebuild afterward before running the normal tests.

Run from the repository root with its pinned SDK:

```sh
bash experiments/shared-memory/check-lock-regression.sh
```

Extra arguments are passed to `dotnet test`, for example
`-p:TargetFrameworks=net10.0` to check only .NET 10. Run this probe with no other
build or test process using the checkout. The cases have 10-second test
limits and five-second synchronization limits; no memory stress is involved.
