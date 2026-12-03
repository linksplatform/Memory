<!-- markdownlint-disable-next-line MD043 -->
# Migration and verification

## Migration decisions

- The .NET SDK is pinned to 11.0.100 with SDK-default C# and integrated Source
  Link. The projects use the runtime's mapped-file APIs. The tests now run
  xUnit v3 under Microsoft.Testing.Platform and use Coverlet's MTP extension.
  The runner preserves the original 13 tests and emits Cobertura.
  The test project pins the remaining NuGet graph privately. Updating
  Application Insights to 3.2.0 brings its current OpenTelemetry and Azure
  SDK dependencies. The existing API link checks run with the pinned DocFX
  tool. Both NuGet archives include documentation and an icon.
  [Compatibility changes][net] [xUnit migration][xunit]
  [Coverlet MTP][coverlet] [Application Insights 3.2.0][app-insights]
- C++ now uses C++23 mode with the tested GCC and MSVC runners. Conan 2.35.0
  resolves the native inputs in a recipe-revision lock. Its CMake 4.5.1
  recipe matches the Python CMake distribution. The GoogleTest 1.18.0 and
  GSL 5.0.1 majors work with the existing test and span APIs. The old
  CMake policy override and Conan profile rewriting are gone.
  [CMake 4 changes][cmake] [Conan updates][conan]
  [GoogleTest release][gtest] [GSL 5 releases][gsl]
- The pinned checkout and setup-dotnet versions from the two Dependabot
  merges remain in place. Artifact uploads and downloads share the latest
  versions and the package workflows compare the downloaded artifacts with
  their originals. Typst replaces TeX and the Python 2 formatting script.
  The PR produces the PDF and validates the rendered DocFX site. Trusted
  Publishing is available for both main-only NuGet.org release jobs.
  [Checkout release][checkout] [setup-dotnet release][setup-dotnet]
  [Typst release][typst] [NuGet Trusted Publishing][nuget-publishing]
- The Rust checkout moves from the previous interoperability branch tip to
  `platform-mem` 0.8.0. Explicitly remapping to the used size preserves the
  headerless format during exchange. The root Cargo workspace locks the fixture
  and the full upstream test graph together. GitHub Actions uses `--locked`
  with Rust 1.100.1 on Linux and Windows. [platform-mem v0.8.0][mem-rs]
- Dependabot covers NuGet in all project directories, GitHub Actions, Git
  submodules, the Python build lock in `cpp/`, and the root Cargo workspace.
  The Dependabot ecosystem list excludes Conan. The native recipe lock and
  external revision pins remain directly maintained. [Supported ecosystems][dependabot]

## Test and diagnostic evidence

- Initial post-update PR checks on `1f57fe7` passed the C# test, package and
  docs jobs, CTest on both hosted operating systems, the Rust mapper tests,
  nine cross-language writer/reader combinations, the file-array checks, and
  the C++ release archive and Conan package test. Main-only publication was
  skipped. Codacy flagged Markdown formatting and interpreted the Typst file
  as another language. The evidence Markdown was reformatted and the Typst
  entrypoint now uses the `.typst` suffix, which the compiler accepts.
  [C# workflow][first-csharp] [Native workflow][first-cpp]
  [Interoperability workflow][first-interop] [Codacy report][codacy]
- On 2026-12-03, `main` advanced to `0c5d975` with C++ temporary mapped-file
  changes. PR #157 merged that commit and kept its regression tests, Windows
  checks, and mio linkage fix. The C++ release notes retain the mapping changes
  in version 0.3.0. [Upstream merge][new-main]
- The first Windows MSVC build after the merge failed with C2761 in the
  temporary-file overflow test at line 91. MSVC parsed the temporary
  expression in the GoogleTest macro as a declaration of
  `std::numeric_limits<std::size_t>::max`. Braced initialization keeps the
  original overflow check and makes it an expression. The two failed runs
  show the same error at lines 564 and 549, respectively.
  [Native regression run][merge-cpp] [Interoperability run][merge-interop]
- The package round trips reproduced Node DEP0005 on the latest download
  action, including at C# log line 252 and C++ log line 1025. The workflow now
  streams each ZIP without decompression, keeps the digest check, and extracts
  with the hosted runner's unzip. The two PR upload/download checks set
  `NODE_OPTIONS=--throw-deprecation` and compare the extracted contents.
  [C# pack run][merge-csharp] [C++ pack run][merge-deploy]
- Local C# validation on SDK 11.0.100 passed all 13 tests and emitted Cobertura.
  Strict DocFX generation and the existing API link checks passed. Typst
  generated a 17-page PDF. Local C++ configure, compile, CTest and Conan
  package checks passed. The Rust workspace suite and doctests, fixture
  formatting, and workspace Clippy passed. Cargo emitted two manifest notes
  about the upstream profile placement and redundant homepage. The root
  release profile preserves the upstream settings.
- Actionlint 1.7.12 and ShellCheck 0.12.0 passed on the updated workflows.
  `git diff --check` passed on the combined changes.

## Advisories and requirements still open

- NuGet project audit found no vulnerable direct or transitive packages in
  the library, tests, and C# fixture. The test job repeats the locked restore
  with audit failures treated as errors.
- pip-audit 2.10.1 found no known vulnerabilities in the pinned Python graph.
  GitHub's advisory database did not identify affected pins among the
  Actions in use. The download-artifact advisory affects releases from
  4.0.0 up to 4.1.3. [GitHub advisory][artifact-advisory]
- Cargo audit 0.23.0 shows no active vulnerability in the Memory workspace
  lock. The direct upstream test dependency `paste` 1.0.15 is unmaintained
  and has no fixed release. The v0.8.0 submodule's own standalone lock has
  an active advisory in `crossbeam-epoch` 0.9.18 and warnings covering
  `anyhow`, `memmap2`, `rustix`, `tokio`, and `pin-project-lite`.
  The workspace lock removes or upgrades those entries for Memory builds.
  The upstream source and its narrower dependency ranges remain owned by
  platform-mem and its dependencies. The inventory lists the retained
  ranges. [Rust audit report][rust-audit] [Registry inventory](registry.md)
- Conan computed all four locked recipe resolutions. Its ConanCenter advisory
  provider stopped with `Missing authentication token` and requires an
  account registration and token. The unauthenticated NVD keyword query
  for GoogleTest found no entries. A complete Conan audit remains unverified.
  [Conan audit documentation][conan-audit]
- The `main` branch publishing requirement remains open. NuGet.org rejected
  the existing credential with HTTP 403 before either Dependabot merge.
  Successful PR packaging verifies the inputs. A package owner must
  configure the NuGet.org policies for the `csharp.yml` and
  `deploy-cpp.yml` GitHub workflows and the `NUGET_USER` variable, or
  replace `NUGET_TOKEN` with a key authorized for both packages. The
  workflow emits that diagnosis on `main`, where successful registry
  publication still needs verification. [Baseline C# run][baseline-csharp]
  [Baseline C++ run][baseline-cpp] [Current main run][main-deploy]
  [NuGet Trusted Publishing][nuget-publishing]

## Upstream reports

- Asked platform-mem for an opt-in close that persists logical length.
  The reproduced short file is 4096 bytes on v0.8.0 with plain close,
  and 24 bytes after the explicit remap in the Memory fixture.
  [platform-mem #56][rust-close]
- Reported stale and unmaintained entries in the platform-mem release lock,
  with the patched workspace versions and verification commands.
  [platform-mem #57][rust-audit]
- Added Memory reproductions and replacement commands to the shared workflow
  and documentation reports. [Workflows #9][workflows]
  [Scripts #38][scripts]
- Recorded the recipe dependency and test-package drift on the original
  upstream recipe PR because the fork disables its issues tracker.
  [Conan recipe PR #27][recipe]
- GitHub Actions' known Node.js `Buffer()` warning is tracked upstream.
  PR artifact round trips exercise the newer pin.
  [download-artifact #484][buffer]

[net]: https://learn.microsoft.com/en-us/dotnet/core/compatibility/11
[xunit]: https://xunit.net/docs/getting-started/v3/migration
[coverlet]: https://github.com/coverlet-coverage/coverlet/releases/tag/v10.1.1
[app-insights]: https://github.com/microsoft/ApplicationInsights-dotnet/releases/tag/v3.2.0
[cmake]: https://cmake.org/cmake/help/latest/release/4.0.html
[conan]: https://docs.conan.io/2/changelog.html
[gtest]: https://github.com/google/googletest/releases/tag/v1.18.0
[gsl]: https://github.com/microsoft/GSL/releases
[checkout]: https://github.com/actions/checkout/releases/tag/v7.0.1
[setup-dotnet]: https://github.com/actions/setup-dotnet/releases/tag/v6.1.0
[typst]: https://github.com/typst/typst/releases/tag/v0.15.1
[nuget-publishing]: https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing
[mem-rs]: https://github.com/linksplatform/mem-rs/releases/tag/v0.8.0
[dependabot]: https://docs.github.com/en/code-security/dependabot/ecosystems-supported-by-dependabot/supported-ecosystems-and-repositories
[first-csharp]: https://github.com/linksplatform/Memory/actions/runs/47118244949
[first-cpp]: https://github.com/linksplatform/Memory/actions/runs/47118245204
[first-interop]: https://github.com/linksplatform/Memory/actions/runs/47118245027
[codacy]: https://app.codacy.com/gh/linksplatform/Memory/pull-requests/157
[new-main]: https://github.com/linksplatform/Memory/pull/143
[merge-cpp]: https://github.com/linksplatform/Memory/actions/runs/47120674777
[merge-interop]: https://github.com/linksplatform/Memory/actions/runs/47120674699
[merge-csharp]: https://github.com/linksplatform/Memory/actions/runs/47120674854
[merge-deploy]: https://github.com/linksplatform/Memory/actions/runs/47120674986
[main-deploy]: https://github.com/linksplatform/Memory/actions/runs/47119138117
[artifact-advisory]: https://github.com/advisories/GHSA-cxww-7g56-2vh6
[conan-audit]: https://docs.conan.io/2/reference/commands/audit.html
[baseline-csharp]: https://github.com/linksplatform/Memory/actions/runs/47115457553
[baseline-cpp]: https://github.com/linksplatform/Memory/actions/runs/47114991033
[rust-close]: https://github.com/linksplatform/mem-rs/issues/56
[rust-audit]: https://github.com/linksplatform/mem-rs/issues/57
[workflows]: https://github.com/linksplatform/Workflows/issues/9#issuecomment-7380401619
[scripts]: https://github.com/linksplatform/Scripts/issues/38#issuecomment-7380401556
[recipe]: https://github.com/linksplatform/conan-center-index/pull/27#issuecomment-7380610826
[buffer]: https://github.com/actions/download-artifact/issues/484
