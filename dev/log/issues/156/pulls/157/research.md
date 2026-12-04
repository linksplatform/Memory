<!-- markdownlint-disable MD043 -->
<!-- markdownlint-configure-file { "MD013": { "tables": false } } -->

# Issue 156 dependency research and plan

The starting point is [`92e21cf` on main][source-1], plus the placeholder commit
on [PR #157][source-2]. I reviewed the [issue][source-3], its [CI
follow-up][source-4], the pull request conversation and inline review endpoints,
and the sub-issues endpoint. There were no required sub-issues or PR review
comments at the start. The modernizations in [#145][source-5], [#147][source-6],
and [#148][source-7] establish the existing DocFX, packaging, and workflow
security requirements. The [linked dependency practices][source-8] informed the
inventory, migration, lock and advisory checks below.

## Requirements and planned evidence

| Requirement | Options and chosen plan | Evidence |
| --- | --- | --- |
| Diagnose every failed default-branch run reported by the issue and keep the merged action updates | Check runs before and after both merges. Keep checkout 7 and setup-dotnet 6. Reuse SDK packaging, verify it in the PR and keep a specific main-only error for missing NuGet.org publishing access. Investigate NuGet Trusted Publishing as a maintained credential alternative. | Run IDs and line numbers below, PR package jobs, and a main publication run once authorized. |
| Update every C# project, test/build tool, runtime dependency and transitive lock | Install the latest stable SDK once with `global.json`. Adopt framework-provided Source Link and mapped-file assemblies. Compare VSTest and Microsoft.Testing.Platform for xUnit v3 and Coverlet. Lock each restore and verify test count, coverage, docs, fixtures, and pack. | SDK and package commands, NuGet locks, integration tests, and advisory results. |
| Update every workflow action including reusable or composite jobs | Resolve tags to full SHAs. Use current artifact and Python actions. The shared C++ workflow needs a local CTest path because its current implementation fails to execute tests. | Compare every `uses` across the tree and run actionlint, Linux and Windows jobs. |
| Update infrastructure and check other languages | Advance the Rust gitlink to the released upstream commit. Check the lost interoperability example and adapt it in this repository. Discover and update the Conan recipes plus the C++ standard, CMake, Conan CLI, Python, and Rust versions used by CI. | Gitlink, locked native install, release packaging, Rust checks, and all writer/reader combinations. |
| Keep dependency automation covering all manifests | Use Dependabot's per-directory NuGet config, GitHub Actions, submodule, and any newly owned manifest ecosystems. Consider a custom Renovate manager for Conan pins. | Compare the manifest inventory with configuration and record unsupported automation. |
| Cross majors deliberately and remove redundant code | Read release and migration notes, replace framework packages and retired CI workarounds where equivalents exist, and preserve the behavior checked by existing tests. | Release links and before/after paths, including preserved publishing outputs. |
| Synchronize repeated versions, update floors, lock resolutions, and explain any remaining difference | Use one SDK pin, one C++ standard for local builds and CI, one Conan tools installation path, and consistent Conan recipe versions. Document any externally owned or constrained dependencies. | Cross-tree search, source and lock inventory, locked restores. |
| Build, test, lint, and audit every ecosystem with no new deprecations | Use C# test/docs/pack, CMake/CTest/package, Actions lint and CI, Rust format, Clippy, and tests, and package advisory tools. Run local compiles sequentially within the memory limit. | Verification results and exact PR commit runs. |
| Search upstream issues and report general logic or bugs that need workarounds | Search upstream issue trackers first, reference existing reproducible reports when they cover the same defect, and report distinct verified findings. | Upstream links with reproductions and retained local workarounds. |
| Complete the update in PR #157 with `Fixes #156` | Commit coherent migrations, verify the current `main` is incorporated, review the final diff, push only the prepared branch, and monitor CI and review apps. | PR description, exact head commit and checks. |

## Baseline CI evidence

- C# [run 47115457553][source-9] used `92e21cf`. Its 13 tests passed at full log
  line 443, and API docs passed. The NuGet.org publication failed with HTTP 403
  at lines 1508–1510. The independent GitHub Packages publish passed. The
  existing artifact v4 actions emitted Node.js runtime and dependency
  deprecations at lines 209–215, 241, 1692–1698, and 1752.
- C++ deployment [run 47114991033][source-10] used `4cad4b7` before either
  action merge. CTest, the Conan test package, and NuGet packing passed. Its
  NuGet.org upload returned HTTP 403 at lines 1022–1024. The v7 download action
  warned about `Buffer()` at lines 989–990 and 1071–1072.
- C# also failed on `79a49ee` and `4cad4b7`. The failed step on `92e21cf` reads
  an existing repository secret. C++ reproduced the same registry response
  before either action merge. The repository has
  an existing action-level instruction to rotate the secret. Registry
  authorization cannot be established from a successful package build.
- `Test cpp` [run 47114992190][source-11] compiled the tests. Its [pinned shared
  workflow][source-12] stops after `cmake --build`. The green status verifies
  compilation alone.

## .NET and tools registry inventory

| Dependency | At start | Latest stable on 2026-12-03 | Source and direction |
| --- | --- | --- | --- |
| .NET SDK, runtime and C# | SDK `8.0.x` and `10.0.x`, projects `net8.0` equivalent, C# `latest` | SDK `11.0.100`, runtime `11.0.0` and SDK-default C# 15 | [Release metadata][source-13], [.NET 11 compatibility][source-14]. |
| Microsoft.NET.Test.Sdk | 17.1.0 | 18.12.0 | Upgrade or replace with the modern integrated runner. [VSTest release][source-15] |
| xunit | 2.4.1 | 2.9.3 for legacy package, 4.0.3 for xunit.v3 | [v2 package][source-16], [v2 to v3 migration][source-17], [v3 release][source-18]. |
| xunit.runner.visualstudio | 2.4.3 | 4.0.1 | The VSTest path needs the adapter. [Adapter package][source-19] |
| coverlet.collector | 3.1.2 | 10.1.1 | `coverlet.MTP` 10.1.1 is the native runner equivalent. [Coverlet release][source-20] |
| Microsoft.SourceLink.GitHub | 1.1.1 | 11.0.100 | The SDK includes the GitHub provider. [NuGet metadata][source-21] |
| System.IO.MemoryMappedFiles | 4.3.0 | 4.3.0 | Use the .NET runtime assembly to remove the obsolete compatibility graph. [NuGet metadata][source-22] |
| Platform.IO | 0.5.1 | 0.5.1 | Report or pin any transitive version drift. [NuGet metadata][source-23] |
| DocFX | 2.81.0 | 2.81.0 | Keep docs validation. [NuGet metadata][source-24] |

## Actions and infrastructure inventory

| Dependency | At start | Latest stable or selected upstream revision | Source and direction |
| --- | --- | --- | --- |
| actions/checkout | 7.0.1 | 7.0.1 | Preserve #152. [v7 release][source-25] |
| actions/setup-dotnet | 6.1.0 | 6.1.0 | Preserve #151 and use `global-json-file`. [v6 release][source-26] |
| actions/setup-python | 5.6.0 | 7.1.0 | Use the current runtime and Python registry version. [v7 release][source-27] |
| actions/upload-artifact | 4.6.2 and 6.0.0 | 7.0.2 | [v7 release][source-28]. |
| actions/download-artifact | 4.3.0 and 7.0.0 | 8.0.2 | Check for the Buffer deprecation on the new pin. [v8 release][source-29], [deprecation report][source-30] |
| NuGet/login | — | 1.2.0 | Use Trusted Publishing on main when configured. [Release][nuget-login] |
| typst-community/setup-typst | — | 5.3.3 | Install the pinned PDF compiler. [Release][typst-action] |
| Typst | — | 0.15.1 | Generate the source PDF directly. [Release][typst-compiler] |
| ahmadnassri/action-dependabot-auto-merge | 2.6.6 | 2.6.6 | Retain the Dependabot-only guard. [Upstream release][source-31] |
| linksplatform/Workflows | `06a7067` | `06a7067` (unreleased main head) | Run CTest in this repository. [Pinned workflow][source-12], [upstream #9][source-32] |
| LinksPlatform Scripts | floating `main` | `56123b0` (unreleased main head) | Use built-in package tooling and pin any retained PDF steps. [Source][source-33] |
| LinksPlatform Conan index recipe | `435ad91` | `435ad91` (unreleased default branch head) | [Source][source-34]. |
| Shared NuGet icon | `18469f4` | `18469f4` for the file | Embed the icon to address NU5048. [Asset history][source-35] |
| Native NuGet MSBuild targets | `ed0dc70` | `ed0dc70` for the file | [Asset history][source-36]. |
| Rust submodule | `3fe056d` | `v0.8.0` / `022921f` | [Release and behavior changes][source-37]. |
| Rust compiler/Cargo | floating runner stable | 1.100.1 | [Rust stable channel manifest][source-38]. |
| Python | Windows 3.12 and Linux runner default | 3.15.2 | Check the hosted runner distribution separately. [Python release tags][source-39] |
| CMake | build minimum 3.13, hosted runner executable | 4.5.1 | Confirm all builds pass without the compatibility override before removing it. [Kitware release][source-40] |
| C++ dialect | C++20 | C++23 published standard | Verify Linux and Windows hosted compilers. [ISO/IEC 14882:2024][source-41] |
| Conan CLI | unpinned and `>=2,<3` | 2.35.0 | [PyPI package][source-42]. |
| Conan GoogleTest | `cci.20210126` | 1.18.0 | [Conan Center][source-43], [GoogleTest release][source-44]. |
| Conan mio | `cci.20201220` | `cci.20230303` | The release recipe requires this version. [Conan Center][source-45] |
| Conan ms-gsl | 4.0.0 | 5.0.1 | [Conan Center][source-46], [GSL 5 release history][source-47]. |

NuGet versions were read from its v3 flat-container registry. GitHub Actions,
Rust and external source dependencies were checked against upstream releases and
commit references. Conan versions were checked against the `conancenter` remote
as well as the Conan Center Index manifests. There are no Docker, Terraform,
Helm, pre-commit, npm, or independent root Rust manifests at the starting
commit. The Rust submodule owns its standalone manifests and lock. The new
Memory workspace resolves its tested Rust graph in a separately owned lockfile.
See the [Dependabot ecosystem list][source-48] and [Renovate
managers][source-49] for automation options.

[source-1]: https://github.com/linksplatform/Memory/commit/92e21cf8b105036029e09112a107881eb8fd1809
[source-2]: https://github.com/linksplatform/Memory/pull/157
[source-3]: https://github.com/linksplatform/Memory/issues/156
[source-4]: https://github.com/linksplatform/Memory/issues/156#issuecomment-7379813409
[source-5]: https://github.com/linksplatform/Memory/pull/145
[source-6]: https://github.com/linksplatform/Memory/pull/147
[source-7]: https://github.com/linksplatform/Memory/pull/148
[source-8]: https://github.com/link-assistant/hive-mind/blob/main/docs/DEPENDENCY-UPDATE-BEST-PRACTICES.md
[source-9]: https://github.com/linksplatform/Memory/actions/runs/47115457553
[source-10]: https://github.com/linksplatform/Memory/actions/runs/47114991033
[source-11]: https://github.com/linksplatform/Memory/actions/runs/47114992190
[source-12]: https://github.com/linksplatform/Workflows/blob/06a7067ca2f68b088cc4a016313243f1b2a419cd/.github/workflows/cpp-test.yml
[source-13]: https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json
[source-14]: https://learn.microsoft.com/en-us/dotnet/core/compatibility/11
[source-15]: https://github.com/microsoft/vstest/releases/tag/v18.12.0
[source-16]: https://www.nuget.org/packages/xunit
[source-17]: https://xunit.net/docs/getting-started/v3/migration
[source-18]: https://github.com/xunit/xunit/releases/tag/v3-4.0.3
[source-19]: https://www.nuget.org/packages/xunit.runner.visualstudio/4.0.1
[source-20]: https://github.com/coverlet-coverage/coverlet/releases/tag/v10.1.1
[source-21]: https://www.nuget.org/packages/Microsoft.SourceLink.GitHub/11.0.100
[source-22]: https://www.nuget.org/packages/System.IO.MemoryMappedFiles/4.3.0
[source-23]: https://www.nuget.org/packages/Platform.IO/0.5.1
[source-24]: https://www.nuget.org/packages/docfx/2.81.0
[source-25]: https://github.com/actions/checkout/releases/tag/v7.0.1
[source-26]: https://github.com/actions/setup-dotnet/releases/tag/v6.1.0
[source-27]: https://github.com/actions/setup-python/releases/tag/v7.1.0
[source-28]: https://github.com/actions/upload-artifact/releases/tag/v7.0.2
[source-29]: https://github.com/actions/download-artifact/releases/tag/v8.0.2
[source-30]: https://github.com/actions/download-artifact/issues/484
[source-31]: https://github.com/ahmadnassri/action-dependabot-auto-merge/releases/tag/v2.6.6
[source-32]: https://github.com/linksplatform/Workflows/issues/9
[source-33]: https://github.com/linksplatform/Scripts/tree/56123b0fa19da3a0a938e386f3037b122d05638a/MultiProjectRepository
[source-34]: https://github.com/linksplatform/conan-center-index/tree/435ad91f44d2fd40c4e4be366163f97333013d65/recipes/platform.memory
[source-35]: https://github.com/linksplatform/Documentation/commits/main/doc/Avatar-rainbow-icon-64x64.png
[source-36]: https://github.com/linksplatform/Files/commits/main/TemplateLibrary.targets
[source-37]: https://github.com/linksplatform/mem-rs/releases/tag/v0.8.0
[source-38]: https://static.rust-lang.org/dist/channel-rust-stable.toml
[source-39]: https://github.com/python/cpython/tags
[source-40]: https://github.com/Kitware/CMake/releases/tag/v4.5.1
[source-41]: https://www.iso.org/standard/83626.html
[source-42]: https://pypi.org/project/conan/2.35.0/
[source-43]: https://conan.io/center/recipes/gtest
[source-44]: https://github.com/google/googletest/releases/tag/v1.18.0
[source-45]: https://conan.io/center/recipes/mio
[source-46]: https://conan.io/center/recipes/ms-gsl
[source-47]: https://github.com/microsoft/GSL/releases
[source-48]: https://docs.github.com/en/code-security/dependabot/ecosystems-supported-by-dependabot/supported-ecosystems-and-repositories
[source-49]: https://docs.renovatebot.com/modules/manager/
[nuget-login]: https://github.com/NuGet/login/releases/tag/v1.2.0
[typst-action]: https://github.com/typst-community/setup-typst/releases/tag/v5.3.3
[typst-compiler]: https://github.com/typst/typst/releases/tag/v0.15.1
