# CI investigation for Memory issue 225

[Issue](https://github.com/linksplatform/Memory/issues/225) · [PR 226](https://github.com/linksplatform/Memory/pull/226) · [Current checks](https://github.com/linksplatform/Memory/pull/226/checks)

## Requirements and evidence

1. Investigate all false alarms, missed failures, warnings and errors in the 15 listed runs. The timeline below covers ten successes, three failures, a cancellation and a conditional skip. It distinguishes software defects from registry permissions, hosted infrastructure and diagnostic text.
2. Check all tracked paths in the C#, C++ and Python templates, including workflows, actions, scripts and tests. The four inventories below compare in both directions. Apply relevant controls across both packages, all three platforms and the shared automation. Report shared defects with reproductions.
3. Apply the linked CI guidance. The last table maps all 17 principles to controls and validation. Keep the implementation, regression tests, evidence and both patch fragments together in PR 226. The [original issue](context/issues-225.json), [draft](context/pr.json), [comments](context/issues-225-comments.json), [sub-issues](context/issues-225-sub_issues.json), [discussion](context/issues-226-comments.json), [inline comments](context/pulls-226-comments.json) and [reviews](context/pulls-226-reviews.json) show no additional scope at intake.

[Run index](runs.tsv) records 45 runs including the 15 requested, seven comparators or related main runs, seven from PR 224 and 16 from PR 226 through 41cbff4. Each has a compressed log and job metadata in ci-logs. Byte counts and SHA-256 digests describe the decompressed logs. Skipped and approval-blocked runs had no step output. The [diagnostic index](diagnostics.tsv) points to specific lines. For example, run `gzip -dc ci-logs/52136186409.log.gz | nl -ba | sed -n '450,456p'` here. The cancelled run uses all five available top-level transcripts from GitHub's log archive because the CLI returned only partial output. Later verification runs are available on the PR. Times below are UTC in December 2026.

## Timeline, causes and corrective actions

**23 December 21:18 and 25 December 21:52** — Managed Dependabot runs 51440426216 and 51853423900 each warned at line 68 about rehashing ca-certificates.crt. The file bundles multiple certificates and rehash expects one per input. Both updates succeeded. Keep TLS verification enabled. Only the hosted image maintainer can change this step. The [existing report](https://github.com/dependabot/dependabot-core/issues/16738#issuecomment-8006995664) covers it. Retain the separate scheduled Dependabot health checks and their [regressions](checks/focused.log).

**27 December 09:49** — File array 52090509017 and Test cpp 52090509056 passed on 26c63ce. The failed Windows pthread probes at lines 414 and 561 test libc capabilities during CMake configuration. Generation and CTest passed. Keep the platform tests and compiler warning checks. At 14:56 run 52126278911 provided a successful baseline on the same Intel macOS label. Its full C++ fixture and tests build took 66 seconds.

**16:16:07** — [PR 223](https://github.com/linksplatform/Memory/pull/223) merged as 484f1f8. At 16:16:11 comments 52136186354, C# change detection 52136186421 and documentation 52136186399 started and all passed. Lines 1059–1060 of the documentation log confirm the expected Pages revision. Retain those checks. The concurrent native audit failed at 52136186367 line 568 for the same reason as the following day's scheduled audit.

### Two release writers saved versions before a shared authorization failure

At 16:16:22 C# run 52136186409 lines 262 and 266 showed a configured credential and base 484f1f8. The writer saved 0.19.0 at 16:16:23 in 0bead74. Authentication then failed with HTTP 403 at 16:16:36, line 455. The C++ writer saved 0.10.0 at 16:16:37 in d816238. Run 52136186426 line 463 recorded HTTP 403 at 16:16:51. The [key metadata](context/release-credential-metadata.json) dates to 2022. The server denied access. Expiration, ownership and scope cannot be distinguished from that response. The latest [GitHub receipts](releases.jsonl) still point to 4 December. The [C#](context/platform.memory.json) and [C++](context/platform.memory.templatelibrary.json) public indexes lack the saved versions.

A key-presence check allowed both writers to consume changes before discovering the denial. Even successful temporary-key creation can miss an incorrect package glob. [NuGetGallery's implementation](https://github.com/NuGet/NuGetGallery/blob/e7340a6efd1b81e20fbd6d1406575009b6685d80/src/NuGetGallery/Controllers/ApiController.cs#L326-L410) defers the owner check and evaluates the original push credential on GET. Use the existing public versions 0.4.1 and 0.1.0 for that check. Do not follow redirects or log the credential or response. Distinguish denial from a transient or unexpected response. A successful check establishes current access to that package, without guaranteeing a future upload.

Plan without writing. Skip authentication for an empty queue. Authenticate via [NuGet/login](https://github.com/NuGet/login) or the scoped key before the serialized writer checks main again. Test C# even on denial. Resume the saved commit before processing later fragments. Check archive integrity, identity and the [NuGet size limit](https://learn.microsoft.com/en-us/nuget/nuget-org/nuget-org-faq) for both packages and C# symbols. Require an anonymous matching package download before either GitHub release. This also covers duplicate pushes and delayed indexing.

Reproduce with the [workflow dependency tests](checks/order-before.log), [read-only plan](checks/release-before.log), [scope fixture](checks/scope-before.log) and [simulated oversized archive](checks/size-before.log). See the [release tests](checks/release.log) and [package tests and live public downloads](checks/packages.log). PR previews are 0.19.1 at 52380993199 line 195 and 0.10.1 at 52380993253 line 309.

**Blocked in production.** A package owner must configure [Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) for both workflows and set NUGET_USER, or renew NUGET_TOKEN with push permission for both IDs. Run both workflows on main and check the saved versions, public downloads and subsequent queued patches. A PR cannot validate that credential or publish those versions.

### One macOS job exceeded its budget

Run 52136186612 started its macOS fixture job at 16:16:20. [Step metadata](context/mac-steps.json) confirms successful C#, dependency installation and configuration. Step 8 started the default C++ build at 16:18:27. CTest and Rust remained pending. The [annotation](context/161214217711.annotations.json) reports the 20-minute limit. GitHub marked the job cancelled at 16:41:21. The other five jobs passed. Two archive downloads omitted the cancelled job and its [individual transcript](context/macos.log) returned HTTP 404 BlobNotFound. The evidence cannot distinguish a stalled compiler from a lost runner.

The interop job unnecessarily built the native test suite on each OS. Use [CMake's target selection](https://cmake.org/cmake/help/latest/manual/cmake.1.html#build-a-project) for MappedFileFixture and retain the full CTest matrix in cpp-test.yml. Bound the build step to six minutes within the same job budget and save compiler output on failure when the runner is available. CI_VERBOSE=true enables command details. A lost runner may still prevent artifact upload. [Before](checks/interop-before.log) and [after](checks/interop.log) exercise the workflow command, failure propagation and platform coverage. PR 52380993185 lines 1522 and 1540–1542 show the macOS target building in 13 seconds at 20:42:12–25. All six interop jobs passed, as did the native suite in 52380993179. This verifies the smaller build and retains the unresolved historical cause.

**16:16–16:41** — Recovery runs 52136227090, 52136247403, 52136277899 and 52139316620 each left an acquired job intact at line 166. Retrying credentials or a job that ran would conceal the failure. Keep bounded retries for confirmed acquisition failures. [Recovery fixtures](checks/focused.log) cover both cases.

### Missing native provider access and incomplete inventories

**28 December 14:07** — Workflow triggers 52311612962 passed. Its negative fixtures deliberately expect invalid configurations to fail. At 17:12 CodeQL 52344880417 completed all four language analyses successfully. Deprecated option descriptions and query names such as failed extractor invocations appear in CLI metadata. They do not indicate findings. PR 52380993226 and 52380993271 repeated these checks.

Repository checks 52344889686 produced a four-component inventory at line 153. CONFIGURED=false at 166 led to the [explicit failure](context/161897336474.annotations.json) at 168–169 and failed summary at 187. OSV filtered eight local or unscannable entries at 603. Its clean result at 605 covers only what it scanned. Recovery 52344963367 line 166 correctly preserved the failure.

[Conan audit](https://docs.conan.io/2/reference/commands/audit.html) accepts CycloneDX. Keep the SBOM because [Conan 20669](https://github.com/conan-io/conan/issues/20669) describes lockfile-only omissions of build requirements. Removing any one dependency [previously passed](checks/incomplete.log). Check declared libraries against runtime references and require the CMake tool in build requirements before validating the full provider reply. [Tests](checks/focused.log) cover partial inventories, provider errors, absent tokens and nonzero CLI exits. PR 52380993209 line 431 explicitly reports inventory-only coverage.

**Blocked in production.** The provider requires [registration](https://conan.io/audit/register) and token activation. Set CONAN_AUDIT_PROVIDER_TOKEN_CONANCENTER in Actions secrets and rerun Repository checks on main. The trusted job continues to fail with instructions while access is missing. No live vulnerability verdict is available for the native dependencies.

### Successful updater left all validation waiting

**19:23:03** — Rust updater 52367848002 line 189 moved the proposed pin from 0.10.0 to 0.11.0. Lines 351, 356 and 358 show [PR 224](https://github.com/linksplatform/Memory/pull/224) and e8dd5d8 at 19:23:35. At 19:23:37 [all seven workflow runs](approval.json) returned action_required with zero jobs. Recovery 52367952209 skipped at 19:23:39 because the upstream updater succeeded. This was an expected condition, with no runner failure.

[GitHub's workflow token rules](https://docs.github.com/en/actions/concepts/security/github_token) explain the approval gate. The updater checked its local Rust fixture but stopped at PR creation. Now check paginated run registration for the exact PR and head, including Rust and interop. Fail on approval, missing validation or unsuccessful required runs. Queued jobs still need to finish before merge. [Live read](checks/approval.log) and [mock replays](checks/update.log) distinguish the outcomes. A writer must review and approve the existing PR separately. For unattended future updates install a [repository-scoped GitHub App](https://github.com/actions/create-github-app-token) with contents and pull request write permissions and configure RUST_UPDATE_APP_CLIENT_ID and RUST_UPDATE_APP_PRIVATE_KEY. No approval, installation or changes to PR 224 were performed.

**20:26–20:44** — Issue 225 opened at 20:26:26. The draft followed at 20:29:25. Four initial runs preceded 12 runs on 41cbff4. All executing workflows passed on that revision. Auto-merge skipped. Use the live checks above for later revisions including the updater and package boundary tests.

## Full tree comparison and upstream reports

Compared all 1,288 tracked template entries against d816238 and 8f08126. Rehashed downloaded source files against each recursive Git tree. The template revisions match the [previous comparison](../../../222/pulls/223/README.md). Same, different and absent describe exact paths and object IDs. The family column groups equivalent functionality across layouts. The [reverse comparison](memory.tsv) includes all 777 Memory entries at 8f08126 including the Rust gitlink, before adding this evidence.

| Source and inventory | Same / different / absent | Reuse and scope |
| --- | --- | --- |
| [C# 33dced9](https://github.com/link-foundation/csharp-ai-driven-development-pipeline-template/tree/33dced997cebcdd6b660a4e080ef42f6f9a073af) · [376 entries](csharp.tsv) | 1 / 8 / 367 | Locked restore, warning failures, changesets, package preflight, retries, artifact and registry verification. Share the checks with C++ and verify C# symbols. |
| [C++ 49e80f4](https://github.com/link-foundation/cpp-ai-driven-development-pipeline-template/tree/49e80f4aa7babfee3a203b882dd62ff1f254ad65) · [557 entries](cpp.tsv) | 0 / 10 / 547 | Adapt package-specific GET, upload size check, Conan coverage and build diagnostics. Preserve native profiles, sanitizers, consumer checks, recovery and separate cross-language fixtures. |
| [Python d22a817](https://github.com/link-foundation/python-ai-driven-development-pipeline-template/tree/d22a817e26884b15314a2244057d44caa358c09f) · [355 entries](python.tsv) | 0 / 9 / 346 | Lock CI tools, lint and test scripts, validate API responses and archive metadata. Python supports automation here. Memory distributes no Python wheel, template installer, npm or container package. |

The 56 workflow policy and 42 change detection files map to workflow-triggers.yml, path filters and change detection. The 71 release and 25 artifact verification entries map to prepare-release.yml, the two package workflows and shared actions. The 41 audit, 16 source check and 14 hosted capacity entries map to quality.yml, analysis.yml, compiler diagnostics and runner-recovery.yml. The 36 documentation entries map to Pages and link checks. The remaining paths cover project files, tools and template distribution. Shell is checked alongside Python and YAML.

Reported the [C# scope gap](https://github.com/link-foundation/csharp-ai-driven-development-pipeline-template/issues/147) with a [mock reproduction](checks/template-preflight.log). Reported approval-blocked automation in [C#](https://github.com/link-foundation/csharp-ai-driven-development-pipeline-template/issues/148) and [C++](https://github.com/link-foundation/cpp-ai-driven-development-pipeline-template/issues/82). Each report contains a workaround and code changes to consider. Related issues already cover [Conan provider errors](https://github.com/link-foundation/cpp-ai-driven-development-pipeline-template/issues/80), [Python bot metadata](https://github.com/link-foundation/python-ai-driven-development-pipeline-template/issues/224) and [release receipts](https://github.com/link-foundation/python-ai-driven-development-pipeline-template/issues/218).

## Applying the [CI/CD guidance](https://github.com/link-assistant/hive-mind/blob/main/docs/CI-CD-BEST-PRACTICES.md)

Reviewed guidance blob e60a560ebc549052454b552c0737baa093216922.

| Principle | Controls and verification |
| --- | --- |
| 1. Relevant triggers | Include shared helpers, mocks and gitlinks. Exercise event and path policy across all 18 workflows. |
| 2–5. Size, formatting, analysis and early feedback | Retain staged file limits, Ruff, ShellCheck, compiler diagnostics and CodeQL. Preflight publication before writes, bound expensive steps and let independent checks run. |
| 6–9. Changesets, merge result, hooks and releases | Test merged PR content, keep the staged hook and both patch fragments. Save releases under a lock and verify the downloaded package before issuing a receipt. |
| 10. Concurrency | Re-evaluate main inside the shared writer queue. Keep Pages and updater writes separate. Preserve ready-for-review checks. |
| 11–14. Secrets, docs, native runners and workflow validation | Scope credentials to trusted jobs, scan with Gitleaks, use Lychee and verify Pages. Build on native runners. Validate pinned workflows with [actionlint](https://github.com/rhysd/actionlint), [zizmor](https://docs.zizmor.sh/) and regression fixtures. |
| 15–17. Dependency tree, publication and external failures | Keep dependency review, [OSV-Scanner](https://github.com/google/osv-scanner), transitive NuGet audit and the Conan SBOM. Distinguish denied, unknown and incomplete results from clean scans. Diagnose child approvals, unavailable runners and registry delays separately. |

Run the focused tests from the repository root with Python 3, PyYAML, Bash and jq. The shell fixtures use mock responses and temporary repositories. No production credentials are required.

```sh
python3 experiments/release-automation/test_release.py
python3 experiments/release-automation/test_workflow.py
bash experiments/release-automation/verify-nuget.sh
python3 experiments/ci-audit/test_interop.py
python3 experiments/ci-audit/test_audit.py
python3 experiments/ci-audit/test_native_workflow.py
bash experiments/rust-submodule-updates/check-runs.sh
bash experiments/workflow-triggers/check.sh
```
