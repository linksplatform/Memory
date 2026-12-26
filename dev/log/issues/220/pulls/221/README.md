# Memory CI investigation for issue 220

[Issue 220](https://github.com/linksplatform/Memory/issues/220) · [PR 221](https://github.com/linksplatform/Memory/pull/221) · [Current checks](https://github.com/linksplatform/Memory/pull/221/checks)

## Scope and evidence

- Investigate every failure, warning, possible false alarm and missed failure in the 15 named runs. The timeline below maps each run to the cause, corrective action and verification. The issue contained five failures, one conditional skip and nine successes. Two runs predate the main revision. The intake snapshots include the original request, sub-issues, issue discussion, draft PR, conversation, review summaries and inline comments. There were no sub-issues or additional instructions at intake.
- Compare complete trees in language priority order, reuse applicable CI practices across the repository and report shared problems upstream. The inventories and practice table below map those requirements. Shell is included in the comparison.
- Deliver one PR covering both packages, the updater, automation and documentation. No change to a public API, branch protection, secrets or published package is required for PR validation. A successful live protected release and a real provider verdict remain blocked.
- [Run index](runs.tsv) lists all 15 requests, both related Pages runs and all 19 draft PR runs through f328c2c. All timestamps are UTC. For each run, ci-logs contains compressed GitHub job metadata and the available aggregate log. SHA-256 and line counts refer to the uncompressed log. Inspect a range with `gzip -dc ci-logs/51853416549.log.gz | nl -ba | sed -n '930,934p'`. Skips have no step output. GitHub returned an empty ZIP for cancelled 51853597685. Its CLI error, job metadata and [cancellation annotation](pages-cancellation.json) preserve what was available. Subsequent runs appear in the live checks above.

## Timeline, diagnoses and verification

All dates are in December 2026.

**21 Dec, 18:08:59** — Rust updater 50865812887 ran on 6d61b82. Selecting mem-rs v0.9.0 with the old fixture reproduces E0599 at lines 258 and 286. The removed methods were from_path_for_exchange and open_for_exchange. Cargo exited 101 at 316. Git warned about abandoning the old pin at 175. Cargo reported ignored nested profiles and redundant homepage metadata at 192–213. [PR 198](https://github.com/linksplatform/Memory/pull/198) already moved the fixture to from_path and open with explicit truncation, and pinned 0a5b7b2. The updater anchors the previous pin, installs without self-update, prepares the disposable Rust manifest and restores it before proposing the update. Keep these safeguards while [mem-rs 60](https://github.com/linksplatform/mem-rs/issues/60) is open. Extend PR selection to the gitlink, .gitmodules and both Cargo inputs and serialize update writers. 51858751715 verified the real release and manifest fixtures. 51858751708 exercised mapper persistence and all nine language pairings on three OSes. No newer pin was available to publish.

**23 Dec, 21:18:33 and 25 Dec, 21:52:55** — Both hosted Dependabot runs, pip 51440426216 and Rust toolchain 51853423900, emitted the multi-certificate bundle rehash warning at line 68. Both completed. A bundle is unsuitable as a single hashed certificate. Retain TLS checks, follow [the existing image report](https://github.com/dependabot/dependabot-core/issues/16738#issuecomment-8006995664) and check outcomes separately. Scheduled health checks flag PRs older than 14 days or with more than two rebase banners. Explicit Bash pipefail now prevents a failed comments API read from looking like zero banners. The repository cannot change the managed updater image.

**25 Dec, 21:52:47** — [PR 219](https://github.com/linksplatform/Memory/pull/219) merged as 750fd20. The following workflows started at 21:52:51. [PR 214](https://github.com/linksplatform/Memory/pull/214) had already added warning gates and recovery checks. Their outcomes were revisited on the new toolchain.

| Main run | Finding and plan | PR evidence |
| --- | --- | --- |
| 51853416635 Test cpp | Compiler and sanitizer coverage passed. Pin the actual hosted images and keep explicit toolchains and diagnostic gates. | 51858751730 |
| 51853416536 File array regression | Passed on all three platforms. Keep the matrix and its bounded time limits. | 51858751706 |
| 51853416530 Interoperability | Windows CMake pthread probes failed at 3949 and 4113. These are feature probes. Configuration and the actual tests succeeded. Keep native threading and check the final test result. | 51858751708 |
| 51853416538 Source detection | Passed. Keep the separate C# path and PDF change checks. | 51858751699 and 51858751765 |
| 51853416573 Check comments | Passed. Keep source and negative comment fixtures. | 51858751712 |
| 51853416547 Workflow triggers | Passed but allowed incompatible overlay configuration, mutable runners and cancellation of review checks. Add negative fixtures and run all 18 workflow definitions through the checker. | 51858751728 and [focused checks](checks/focused.log) |
| 51854061671 Recovery at 21:58:41 | A successful upstream run needs no recovery. Job metadata confirms a conditional skip with no attempted steps. Preserve the three-attempt bound for failure to acquire a runner. Never retry a real test failure via that path. | experiments/ci-audit/check-runner.sh in 51858751728 |

**21:53:01** — Repository checks 51853416524 line 556 stopped because the Conan provider token was missing. The other dependency scans cannot certify all four native components. [Conan audit](https://docs.conan.io/2/reference/commands/audit.html) accepts a CycloneDX SBOM. The lockfile-only path omits build requirements in the pinned CLI, as reproduced in [Conan 20669](https://github.com/conan-io/conan/issues/20669). Keep the full SBOM, check token presence before installing Conan, expose the secret only to the audit step, propagate CLI exit codes through tee and retain evidence even if the provider fails. A clean-looking response with a top-level error or boolean false count previously passed. Missing data could raise an incidental AttributeError. [Before](checks/220-audit-before.log) and [after](checks/focused.log) show the malformed response tests. PR 51858751740 covers the inventory, dependency review and OSV. It gives no provider verdict.

**21:53:07 and 21:53:31** — C# 51853416569 and C++ 51853416589 each received GH006 at 273 and stopped at 280. [Protection](protection.json) restricts pushes with zero allowed actors. [Matching rules](rules.json), [secret presence](secret-presence.json) and [variable presence](variable-presence.json) distinguish the missing App from a version race. The default workflow token cannot make this push. [Branch restrictions](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches/about-protected-branches) permit an authorized App. Before staging new fragments on this repository's protected main, check App and NuGet settings together. Preserve no-op and saved-release recovery, token fallback elsewhere and the actual server denial for a misconfigured identity. Retry only when the tip moved. The disposable remote tests simulate refused pushes and missing settings for both packages. See [before](checks/220-before.log), [after](checks/220-release.log) and 51858751737. Both package previews and digests passed at 51858751733 line 291 and 51858751729 line 1345.

**21:53:09 and 21:53:39** — Analysis 51853416544 lines 2777 and 7039 selected overlay-base for manual C# and C++ tracing, then fell back to full analysis. The [pinned action](https://github.com/github/codeql-action/blob/536ab0cf61cdc964bbc218ac93b5274e7c297b2c/src/config-utils.ts#L684-L699) accepts an explicit mode. Use none, preserve manual compiler tracing and retain strict SARIF checks. Limit TRAP writes to the first attempt for new revisions. 51858751774 lines 2652–2653 and 5288–5289 confirm the selected mode. All four reports passed. [CodeQL action 4406](https://github.com/github/codeql-action/issues/4406) includes reproduction and the proposed automatic-selection change.

**21:54:27–57** — Documentation 51853416549 pushed d4bea13 at line 931 and explicitly requested a build. [Pages history](pages.jsonl) records two builds of that SHA created in the same second. Build 1504773321 errored with zero duration. Job 160311918531 was superseded by a higher priority request. The workflow treated the first error as final at lines 932–934, 28 seconds before 1504773323 finished successfully in 30.729 seconds (51853598005). The API history contains 135 successes and 37 errors, 34 with zero duration. Only this pair has been correlated here with the cancellation annotation.

Use the [Pages REST API](https://docs.github.com/en/rest/pages/pages) to watch the exact pushed tip before requesting a build. After four stale observations, request once if no matching build appeared. An unchanged deployment can retry a previous failure. Never repeat an ambiguous POST. Allow up to 24 reads spaced five seconds apart for a replacement, survive transient read errors and reject a stale success or a persistent error. Set the Actions variable CI_VERBOSE=true for each observation. The default logs state changes. [Replay](checks/pages.log), [live GET](checks/pages-live.log) and 51858751765 lines 634–658 cover the race, the deployed SHA and a real artifact round trip. A new production push requires main.

The managed Pages job logged DEP0040, DEP0169 and a Node 20 action migration at 1054, 1060, 1102 and 1187. GitHub supplies those steps in branch publishing mode. Follow [upload-pages-artifact 142](https://github.com/actions/upload-pages-artifact/issues/142) and [deploy-pages 434](https://github.com/actions/deploy-pages/issues/434). A migration to custom Actions publishing would also require switching the repository Pages source and preserving the existing branch site and PDF. This PR keeps branch publishing intact.

**22:29:36 onwards** — Issue opened, draft created at 22:30:11. At 22:39:21 the first implementation run started for f328c2c. All 34 executed checks passed. The skipped jobs were conditional. The subsequent review added ready-event checks, isolated cancellation, pipeline exit handling and a repository-specific App guard. The [regression](checks/220-ready-before.log) caught the missing concurrency policy. The [updated fixtures](checks/220-ready.log) pass. Initial [Ruff diagnostics](checks/220-ruff.log) were corrected before the first push.

## Full tree comparison

Downloaded all three recursive trees and archives. Each tree reported truncated=false. Recomputed the Git blob ID for each file and checked it against the API and the prior 213 inventory. The same template revisions were still current. Reused the functional family labels. Recomputed every path comparison at 750fd20 and 32d874e. [Reverse inventory](memory.tsv) covers all 490 tracked Memory entries before adding this evidence, including the Rust gitlink. Same and different compare Git objects at the same path. Absent indicates a path difference. The functional checks below also cover different layouts.

| Template and inventory | Exact / different / absent on the PR | Applied controls and differences |
| --- | --- | --- |
| [C# 33dced9](https://github.com/link-foundation/csharp-ai-driven-development-pipeline-template/tree/33dced997cebcdd6b660a4e080ef42f6f9a073af) · [376 files](csharp.tsv) | 1 / 8 / 367 | Locked restore, merge checks, warnings, package verification, version fragments, registry authentication, retryable release assets, hosted runner recovery. Template CodeQL uses build-mode none. Memory traces its solution. |
| [C++ d91bf24](https://github.com/link-foundation/cpp-ai-driven-development-pipeline-template/tree/d91bf24b5d48e170730a8eb50aecae08567978e7) · [556 files](cpp.tsv) | 0 / 10 / 546 | Compiler profiles, consumer tests, sanitizers, traced analysis, restricted cache writes, dependency health and native audit. [Template 76](https://github.com/link-foundation/cpp-ai-driven-development-pipeline-template/issues/76) reports the shared missing-token failure and potential overlay issue. See ci-logs/cpp-template-49689449201.log.gz line 423 and cpp-template-50824271848-156854569680.log.gz line 827. The latter selected none successfully. |
| [Python d22a817](https://github.com/link-foundation/python-ai-driven-development-pipeline-template/tree/d22a817e26884b15314a2244057d44caa358c09f) · [355 files](python.tsv) | 0 / 9 / 346 | Reuse the prevalidated ZIP extraction design, pinned tools, Ruff, dependency review, script tests, health checks and recovery. Python is tooling here. No PyPI, npm, Bun or template generator distribution exists. |

The templates' security, dependency-audit, Dependabot health and link jobs map to analysis.yml and quality.yml. Their documentation and release jobs map to documentation.yml, csharp.yml, deploy-cpp.yml and prepare-release.yml. Their workflow and infrastructure checks map to workflow-triggers.yml and runner-recovery.yml. The templates use different Pages deployment mechanisms. None repeats the same push plus immediate branch build request. Python and C# lack the C++ native provider setup. Existing components include pinned [download-artifact](https://github.com/actions/download-artifact/issues/484), Python zipfile, [actionlint](https://github.com/rhysd/actionlint), [zizmor](https://docs.zizmor.sh/), [OSV-Scanner](https://github.com/google/osv-scanner) and [hosted runner images](https://github.com/actions/runner-images).

## Application of the [CI/CD guidance](https://github.com/link-assistant/hive-mind/blob/main/docs/CI-CD-BEST-PRACTICES.md)

The guidance file had Git object e60a560ebc549052454b552c0737baa093216922 at review.

| Principles | Implementation and checks |
| --- | --- |
| 1. Relevant changes | Path filters include shared dependencies and workflow inputs. Run affected suites on ready and synchronize. Keep opened and reopened coverage required by Memory's trigger regression. Retain repository-wide merge checks for cross-cutting changes. No dynamic JS workspace graph exists. |
| 2–5. Size, formatting, analysis, ordering | Staged size limits, Ruff format and lint, ShellCheck, compiler warnings, CodeQL, independent jobs and bounded runtimes. Pin Ubuntu 26.04, Windows 2025 and macOS 26 Intel. Test floating labels. Fail before costly release builds. |
| 6–9. Versions, merge, hooks, release | Both patch fragments use the existing automatic release process. The changelog gate rejects manual version edits. Test the GitHub merge commit. The optional .githooks/pre-commit checks staged files. Publish from saved refs, permit safe retries and verify public downloads. |
| 10. Concurrency | Isolate full runs from superseding commits. Use queue max and disable cancellation on writers. Both main version writers share one group and recompute from the fetched tip. Separate queues serialize the Pages branch and the Rust update branch. |
| 11–14. Secrets, docs, containers, workflow lint | Gitleaks redaction, pinned actions, limited token scopes, Lychee, API builds, link checks before and after the ZIP download, actionlint, zizmor and YAML fixtures. No container image is shipped. Keep the lint translation pending [actionlint 711](https://github.com/rhysd/actionlint/issues/711). |
| 15–17. Dependencies, publication and external conditions | Dependency review, OSV, NuGet, SBOM coverage and provider verdicts. Check release credentials, verify package contents, distinguish permanent refusal from a race, bound polling, monitor stalled bot PRs and retain evidence. The shared action uses raw ZIP downloads, digest-mismatch error and throw-deprecation on all five publication downloads. Validate all entries before extraction and retain independent upload digest and byte comparisons. |

## Reproduce from the repository root

With the Python tooling from scripts/requirements.txt installed, run the focused checks below. [Artifact tests](checks/220-verify.log) include delayed availability, refusal, invalid entries and file comparisons. Hosted CI supplies the actual OS matrix. No local full compilation is needed.

```sh
python3 experiments/ci-audit/test_pages.py
python3 experiments/ci-audit/test_audit.py
python3 experiments/release-automation/test_release.py
bash experiments/release-automation/verify-nuget.sh
python3 experiments/verify-artifact/test_verify_artifact.py
bash experiments/workflow-triggers/check.sh
bash experiments/ci-audit/check-runner.sh
bash experiments/rust-submodule-updates/check.sh
python3 experiments/rust-submodule-updates/test_manifest.py
```

## Blocked operational verification

1. Install a release App with Contents read/write and allow it to push under the main branch rule. Configure RELEASE_APP_CLIENT_ID and RELEASE_APP_PRIVATE_KEY. NUGET_TOKEN is present but its scope and ownership remain unverified. Trusted Publishing via NUGET_USER is another option. Follow the [release guide](../../../../../../changelog.d/README.md), rerun csharp.yml and deploy-cpp.yml with C++ publication enabled on main, then verify registry downloads and assets.
2. [Register and activate a Conan token](https://conan.io/audit/register), set CONAN_AUDIT_PROVIDER_TOKEN_CONANCENTER in Actions secrets and run Repository checks on main. Require actual clean verdicts for cmake, gtest, mio and ms-gsl. Until configured, both release workflows with pending changes and the native audit must fail explicitly on main.
3. After integration verify a new Pages push, and monitor the hosted Dependabot and managed Pages warnings until upstream fixes ship. A PR can verify the exact deployed tip, simulate the failed sequence and test artifact transport without writing production branches.
