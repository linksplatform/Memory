# CI investigation for Memory issue 222

[Issue](https://github.com/linksplatform/Memory/issues/222) · [PR 223](https://github.com/linksplatform/Memory/pull/223) · [Live checks](https://github.com/linksplatform/Memory/pull/223/checks)

## Requirements and evidence

1. Check failures, warnings, false alarms and missed failures across all 15 named runs. The timeline covers four failures, ten successes and one conditional skip. Five runs predate the main revision. Intake includes the issue, its comments and sub-issues, draft PR, inline comments, conversation and reviews. All five discussion and sub-issue lists were empty.
2. Compare every file in the three templates in language priority order. The inventories below cover all paths, including CI scripts, tests, workflows, actions and shell tooling. Reuse applicable controls across both packages and all build paths. Report shared problems upstream.
3. Apply the 17 CI/CD principles below. Keep the fixes, automated regression coverage and both release fragments on one branch. The final section identifies the production checks that cannot run on a PR.

[Run index](runs.tsv) includes all 15 requested runs, two historical package runs, three related recovery runs and all 42 PR runs through 5a2d736. Each entry has a compressed aggregate log and job metadata in ci-logs. Counts and SHA-256 digests refer to decompressed log bytes. A skipped workflow has an empty log. For example, run `gzip -dc ci-logs/52090509021.log.gz | nl -ba | sed -n '268,277p'` from this directory. [Diagnostic index](diagnostics.tsv) locates Actions errors, compiler diagnostics and warning messages. Read the job outcomes as well as the text. Subsequent checks are available on the PR. All dates below are UTC in December 2026.

## Sequence and root causes

**4 December, 15:09–15:10** — [C# 0.18.0](csharp_0.18.0.json) and [C++ 0.9.0](cpp_0.9.0.json) received GitHub releases at 15:09:58 and 15:09:35. Both NuGet publication jobs subsequently received HTTP 403, at line 2040 of 47361492899 and line 3437 of 47361492791. In ba2a6a5 the GitHub release and NuGet publish jobs depended on the same builds and ran independently. The GitHub releases therefore linked to packages that [returned HTTP 404](checks/nuget-latest.log) on 27 December. Compare the public [C# index](checks/platform.memory.json) and [C++ index](checks/platform.memory.templatelibrary.json). The repository [credential timestamp](nuget-presence.json) predates both failures. The server message allows several causes including expiration and insufficient scope. Current authorization cannot be inferred from the setting's presence.

The historical C++ log also includes 155 deprecated capacity setter uses, profile detection and legacy Conan notices, plus the deliberate 128 MiB failure in BoundedHeapResize at 3110–3115. The current tree already isolates legacy API tests, enforces compiler diagnostics and checks the exact bounded ASan rejection. See [compiler changes](https://github.com/linksplatform/Memory/commit/c94a94b) and [sanitizer and dependency changes](https://github.com/linksplatform/Memory/commit/6839b5f). These warnings do not recur in the requested C++ run.

The current workflows already wait for publish-nuget before creating a release. Add a workflow policy regression for the [historical ordering](checks/dependency-before.log) and require an independent post-push public download check. On retries, validate the GitHub CLI response before skipping or editing a release. A string draft flag or unrelated tag [previously skipped publication](checks/receipt-before.log). See the [corrected receipt and workflow tests](checks/receipt-after.log). Historical artifacts were left untouched.

**21 December, 18:08:59** — Updater 50865812887 on 6d61b82 selected mem-rs v0.9.0 against an older fixture. Lines 258 and 286 report Rust E0599 for removed from_path_for_exchange and open_for_exchange functions. Cargo exited 101 at 316. Git warned about losing the detached pin at 175, rustup about implicit installation at 189–190 and Cargo about ignored profiles and a redundant homepage at 192–213. [PR 198](https://github.com/linksplatform/Memory/pull/198) already switched the fixture to from_path and open with explicit truncation. Keep the previous pin anchored and install the pinned toolchain explicitly.

The PR check still tested release selection without executing the updater's compatibility test. Share scripts/check-rust-fixture.sh across pull requests and scheduled updates. Build with the lockfile and reopen four mapped file lengths. Keep manifest compatibility checks for old pins. Apply Rust warning failures to docs, interop and updater builds. [mem-rs 60](https://github.com/linksplatform/mem-rs/issues/60) closed on 27 December at 10:32:52. [v0.10.0](https://github.com/linksplatform/mem-rs/releases/tag/v0.10.0) shipped at 10:42:37. Update the gitlink and workspace lock together to 7b49835. [Release selection](rust-selection.log), [workspace check](checks/rust.log), PR 52123733713 line 282 and the complete mapper matrix in 52123733495 verify the result.

**23 December, 21:18:33 and 25 December, 21:52:55** — Managed Dependabot pip graph 51440426216 and Rust toolchain 51853423900 each warned at line 68 that ca-certificates.crt contains multiple certificates. Rehash expects a single certificate or CRL per file. Both jobs finished successfully. Keep TLS validation and track the [managed image report](https://github.com/dependabot/dependabot-core/issues/16738#issuecomment-8006995664). Repository workflows cannot change the image.

The separate scheduled health monitor counted matching comments once per comment, missed PR body banners and accepted empty API output. Replay an empty response or three rebase notices in one fresh PR body. The previous shell loop passed both. Validate paginated arrays and author data, count every bot notice and retain the thresholds of over 14 days or over two notices. Ignore ordinary comments and deleted users. [Tests and live read](checks/bot.log) found no open bot PR at intake. Use CI_VERBOSE=true for individual ages and counts. [Template reproduction](checks/template-bot.log) and the upstream reports below cover malformed metadata.

**25 December, 23:14:15** — C# source detection 51862699409 and trigger checks 51862699404 passed on b082ba6. Preserve both. PR 52123733510 checks paths and 52123733859 exercises all 18 workflow definitions and regression fixtures.

**27 December, 09:49:22** — [PR 95](https://github.com/linksplatform/Memory/pull/95) merged as 26c63ce. Nine workflows began four seconds later.

| Run | Finding, response and verification |
| --- | --- |
| 52090509021 C# and 52090509022 C++ | Both stopped before pushing. See the shared release diagnosis below. |
| 52090508973 Repository checks | Missing provider configuration at 365–367. See native coverage below. |
| 52090508956 Code analysis | All four language reports passed. Retain traced C# and C++ builds and SARIF validation. PR 52123733500 repeated the scans. |
| 52090509035 Comments | Source and fixture checks passed. Keep both in 52123733540. |
| 52090509056 Test cpp | All platforms and sanitizers passed. PR 52123733580 repeated both. The deploy workflow skips its duplicate sanitizer job on PRs. |
| 52090508977 Documentation | Lines 919–920 show successful Pages verification. Preserve exact-commit polling. PR 52123733610 built and checked the artifact without publishing. |
| 52090509017 File array | Three OSes passed. No file array source or workflow changed. Retain the path-filtered regression and its time limits. |
| 52090509045 Interoperability | Windows pthread probes at 3911 and 4075 failed during feature detection. Configuration and the real tests succeeded. Keep cross-language reads and writes on all three OSes. PR 52123733495 passes with strict Rust and .NET settings. |

### Shared release failures and publication checks

Lines 270–271 of both logs give MISSING_RELEASE_APP=true and MISSING_NUGET=false. The script required an App at 276 because the ref was protected. Unlike the earlier [actual GH006 denial](https://github.com/linksplatform/Memory/pull/221), these logs contain no server decision. GitHub distinguishes [protection and push restrictions](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches/about-protected-branches). The later [branch snapshot](branch.json), [404 protection response](protection.json) and [matching rules](rules.json) show an unprotected main at investigation time. They cannot establish exactly when settings changed. [Permissions](permissions.json), [secret presence](secret-presence.json) and [variables](variable-presence.json) show write access by default, neither App setting, a NuGet key and no Trusted Publishing username. No credentials were read or changed.

Let the server evaluate the existing workflow token when both App settings are absent. Keep the [GitHub App action](https://github.com/actions/create-github-app-token) when configured. Before staging, diagnose a partial App and missing NuGet setup together. On a real GH006 or GH013 stop immediately with setup instructions. Recompute only on a moved tip. Preserve no-op and unpublished-release retry paths. Validate both the tag and boolean draft field so a malformed receipt cannot consume queued changes. Use CI_VERBOSE=true for revision, attempt and queue size. See [before](checks/release-before.log), [after](checks/release.log) and [live receipt checks](checks/review.log).

The old anonymous lookup also [accepted a text file](checks/nuget-before.log) returned with status 200. Verify archive CRC, a single bounded UTF-8 root manifest without DTDs, and unique matching package ID and version. Run the same verifier on local packs and anonymous registry downloads. Replays cover retries, denied access, text, stale versions, wrong packages, duplicate IDs and entity definitions. [Live public reads](checks/nuget-public.log) used Platform.Memory 0.4.1 and Platform.Memory.TemplateLibrary 0.1.0. The new previews in 52123733789 line 746 and 52123733641 line 1215 are 0.19.0 and 0.10.0 because pending fragments also contribute. Keep authenticated [NuGet login](https://github.com/NuGet/login) or key verification before release builds. Enforce transitive NU1900–NU1905 errors in the remaining restore paths, including manual analysis and the warning probe.

### Native coverage

52090508973 generated an inventory at 350. CONFIGURED=false at 365 stopped the trusted audit before provider installation. OSV filtered eight local or unscannable entries at 180. Its successful scan at 182 cannot certify all native components. [Conan audit](https://docs.conan.io/2/reference/commands/audit.html) supports an SBOM. Keep that input because [Conan 20669](https://github.com/conan-io/conan/issues/20669) documents missing build requirements in lockfile-only queries.

Validate [cmake, gtest, mio and ms-gsl](checks/native.json) from the lock, reject invalid coordinates, provider errors beside clean data and incomplete verdicts. Record failed, inventory-only or clean coverage in the summary and artifact. The PR has no provider credentials. 52123733576 line 628 explicitly identifies inventory-only coverage. [Before](checks/audit-before.log) and [after](checks/focused.log) include malformed input cases. experiments/ci-audit/test_native_workflow.py replays the actual missing-token step and a CLI returning JSON with a failing exit status. The real main check continues to fail with registration and retry instructions when access is absent.

**09:49:44–09:54:16** — Recovery 52090542025, 52090562556 and 52090569075 left jobs that actually ran intact. Run 52091046432 was skipped by the upstream conclusion condition. No recovery step was attempted. Honor [workflow dependencies](https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax) and retry only confirmed unacquired jobs, at most three attempts. Extend the monitor to the five omitted checks. Empty API output previously [passed inspection](checks/recovery-before.log). Reject missing pages and incomplete failed jobs. [Replay](checks/recovery.log) covers acquired jobs, mixed failures, absent annotations and bounded retries.

**14:12:49 onwards** — The issue was opened and the draft followed at 14:24:00. Four draft runs preceded the implementation runs at 14:35:37. All 12 executing Actions workflows passed on 156637b. Auto-merge was inapplicable. [Codacy findings](checks/codacy-before.tsv) prompted explicit XML bounds and declaration checks, boolean PR ID rejection and review of fixed subprocess commands. The replay executes checked-in workflow steps with an isolated environment. The health command uses gh with a repository path and integer ID without a shell. [Follow-up tests](checks/review.log) include malformed receipts and public package validation.

## Complete tree comparison and upstream work

Compared every tracked template path and Git object with 26c63ce and ad3a285 before updating the evidence. Rehashed each checkout blob against its recursive Git tree. The [reverse inventory](memory.tsv) covers 737 Memory entries including the first evidence snapshot and the submodule. Same, different and absent measure identical paths. Functional families, reused from the prior investigation where possible, also cover layout differences.

| Template | Same / different / absent | Controls and adaptations |
| --- | --- | --- |
| [C# 33dced9](https://github.com/link-foundation/csharp-ai-driven-development-pipeline-template/tree/33dced997cebcdd6b660a4e080ef42f6f9a073af) · [376 entries](csharp.tsv) | 1 / 8 / 367 | Locked restore, transitive warnings, anonymous package validation, changesets, authentication, retries and consumer builds. Use Python zipfile for both NuGet products instead of introducing a JS runtime. |
| [C++ 49e80f4](https://github.com/link-foundation/cpp-ai-driven-development-pipeline-template/tree/49e80f4aa7babfee3a203b882dd62ff1f254ad65) · [557 entries](cpp.tsv) | 0 / 10 / 547 | Native inventory, audit preflight, compiler profiles, sanitizers, diagnostics, recovery and health checks. Since issue 220, 21 files changed and one GCC profile was added. Keep Memory's own Conan profiles and package layout. |
| [Python d22a817](https://github.com/link-foundation/python-ai-driven-development-pipeline-template/tree/d22a817e26884b15314a2244057d44caa358c09f) · [355 entries](python.tsv) | 0 / 9 / 346 | Locked tooling, lint, dependency review, paginated health checks, archive handling and negative fixtures. Python runs automation here. There is no Python, npm or Bun distribution. |

C# and Python trees were unchanged since issue 220. The security and health jobs map to analysis.yml and quality.yml. The release and docs families map to prepare-release.yml, csharp.yml, deploy-cpp.yml and documentation.yml. Infrastructure checks map to workflow-triggers.yml and runner-recovery.yml. Memory adds its own Rust update and interop paths.

Reported [mixed provider errors](https://github.com/link-foundation/cpp-ai-driven-development-pipeline-template/issues/80) and [incomplete PR metadata](https://github.com/link-foundation/cpp-ai-driven-development-pipeline-template/issues/81) with reproductions, workarounds and fixes. See [audit output](checks/template-audit.log) and [health output](checks/template-bot.log). Related reports already cover [Python PR metadata](https://github.com/link-foundation/python-ai-driven-development-pipeline-template/issues/224), [release receipts](https://github.com/link-foundation/python-ai-driven-development-pipeline-template/issues/218) and [C++ preflight](https://github.com/link-foundation/cpp-ai-driven-development-pipeline-template/issues/76).

## Applying the [CI/CD best practices](https://github.com/link-assistant/hive-mind/blob/main/docs/CI-CD-BEST-PRACTICES.md)

Reviewed guidance blob e60a560ebc549052454b552c0737baa093216922.

| Principles | Implementation and checks |
| --- | --- |
| 1. Relevant changes | Include shared scripts, manifests, gitlinks and fixtures in path selection. Preserve opened, reopened, synchronize and ready checks. Test triggers and C# source classification. |
| 2–5. Limits, formatting, analysis and ordering | Keep file-size checks, Ruff, ShellCheck, compiler gates, CodeQL, independent jobs and time limits. Validate inputs before provider installation and release builds. |
| 6–9. Changesets, merge, hooks and release | Both patch fragments enter the existing release queue. Validate the PR merge tree. Keep the optional staged pre-commit hook, saved releases, content digests and public downloads. |
| 10. Concurrency | Preserve the shared version queue with a fresh main tip and separate Pages and Rust writer queues. Keep review checks isolated from superseding commits. |
| 11–14. Secrets, docs, containers and workflow quality | Gitleaks with redaction, limited token scope, pinned actions, Lychee and artifact checks, [actionlint](https://github.com/rhysd/actionlint), [zizmor](https://docs.zizmor.sh/) and YAML fixtures. Hosted native runners build each platform. No container image ships here. |
| 15–17. Dependencies, publishing and external failures | Dependency review, [OSV-Scanner](https://github.com/google/osv-scanner), NuGet audit and the native SBOM cover distinct inputs. Preserve separate error states for missing credentials, denied pushes, network failures, unavailable runners, incomplete evidence and delayed indexing. |

## Verification and external limits

[Focused checks](checks/focused.log) cover 36 Python tests, shell fixtures, triggers, Ruff and two zizmor passes. CI runs the build matrices, sanitizer, documentation and security checks. The [final checks](https://github.com/linksplatform/Memory/pull/223/checks) include revisions after the recorded log snapshot.

- A real native verdict requires an owner to [register and activate a Conan token](https://conan.io/audit/register), set CONAN_AUDIT_PROVIDER_TOKEN_CONANCENTER in Actions secrets and rerun Repository checks on main.
- Only a trusted main release can establish current write permission, NuGet scope, publication and anonymous availability of the new versions. If the 403 persists, configure NuGet Trusted Publishing for each workflow or renew the push key for both package IDs. If GitHub denies the push, configure an allowed App as described in the [release guide](../../../../../../changelog.d/README.md). No production write or settings change was attempted.
- The hosted updater's certificate message remains under Dependabot's control. Its upstream report and the two successful runs are the available evidence.
