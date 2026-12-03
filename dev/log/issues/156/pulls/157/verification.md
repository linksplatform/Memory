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
- The Linux native jobs use GCC 16.2.0. Clang and its matching sanitizer
  runtime use 23.1.7 for both sanitizer and release jobs. Explicit C++23 mode
  preserves the selected language dialect across the toolchain update.
  [GCC 16 migration guide][gcc] [Clang 23 migration notes][clang]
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
- The second merge incorporated `dc5e843` from `main`, including the existing
  ASan and UBSan tests and the release gate. All applicable checks passed on
  `ab92d9a`, including Codacy, both C# and C++ runner platforms, the native
  package under ASan and UBSan, and the nine file interoperability pairings.
  [Upstream merge][sanitizer-main] [GitHub checks][merged-checks]
- The follow-up compiler change passed on `e3e4537`. The C++ test log shows
  GCC 16.2.0, MSVC 19.52.37029.0, and Clang 23.1.7, with CTest passing at
  lines 676, 1278, and 2041. Clang also passed the sanitized native package
  test and the archive comparison at lines 1088 and 1206.
  [C++ tests][current-cpp] [Release package][current-deploy]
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
  The resulting contents checks pass at log lines 260 and 1066.
  [C# before][merge-csharp] [C++ before][merge-deploy]
  [C# after][fixed-csharp] [C++ after][fixed-deploy]
- A later C# run on `d650e86` reproduced a separate artifact lookup race.
  The upload returned an ID at line 963. The next step reported the artifact
  missing at line 979, about 0.35 seconds later. The same ID became available.
  Both package verification jobs now wait on the exact ID and use the
  REST-backed download path. A local probe exercised 404 followed by 200,
  persistent 404, and immediate 403. The round trips still check the
  digest and compare the extracted contents. [C# failed run][late-pack]
  On `dc76ff0`, the C# and native round trips both passed. The logs show the
  exact artifact ID and expected SHA-256 digest at lines 288 and 1254,
  respectively, and the archive comparisons pass at lines 301 and 1267.
  [C# verified run][ready-csharp] [Native verified run][ready-deploy]
- On `c879f83`, the native archive upload finalized at line 1171 and metadata
  was visible when the wait step succeeded at line 1225. The artifact action
  then listed the exact ID at line 1254 and received a ZIP endpoint 404 at
  line 1256. A second metadata check cannot establish download readiness.
  The released action delegates ZIP download to the artifact client.
  Its native retry change is still open upstream. The shared package verifier
  retries the documented ZIP endpoint with bounded backoff instead.
  It hashes the downloaded archive against the upload digest before comparing
  its contents to the staged packages. [Failed native job][zip-failed]
  [REST download documentation][rest-zip] [Proposed upstream retry][zip-fix]
- The native job runs five local-server tests covering a readable metadata
  endpoint with a ZIP that changes from 404 to 200, persistent 404, HTTP 403,
  a mismatched digest, and different file contents. The first case fails if
  the ZIP is fetched only once. Hosted CI on `c2eb565` reproduced the
  intermittent 404 at line 1232, then verified the same artifact at line 1234.
  The C# job verified its archive at line 256. Both jobs explain why PR runs
  skip NuGet.org publication. [Native recovery][zip-recovered]
  [C# recovery][zip-csharp]
- Local C# validation on SDK 11.0.100 passed all 13 tests and emitted Cobertura.
  Strict DocFX generation and the existing API link checks passed. Typst
  generated a 17-page PDF. Local C++ configure, compile, CTest and Conan
  package checks passed. The Rust workspace suite and doctests, fixture
  formatting, and workspace Clippy passed. Cargo emitted two manifest notes
  about the upstream profile placement and redundant homepage. The root
  release profile preserves the upstream settings.
- Actionlint 1.7.12 and ShellCheck 0.12.0 passed on the updated workflows.
  Markdownlint passed for this issue's research and evidence files. The
  standalone lint also reports pre-existing findings elsewhere in the root
  README. `git diff --check` passed on the combined changes.

## Advisories and requirements still open

- NuGet project audit found no vulnerable direct or transitive packages in
  the library, tests, and C# fixture. The test job repeats the locked restore
  with audit failures treated as errors. All 41 assemblies from other NuGet
  packages bundled in the DocFX tool were checked against NuGet.org's base
  and update advisory ranges. None matched. Newer releases of those packages
  need an updated upstream DocFX tool bundle. [Registry inventory](registry.md)
- pip-audit 2.10.1 found no known vulnerabilities in the pinned Python graph.
  The GitHub advisory scan found zero matching action pins.
  The download-artifact advisory affects releases from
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
  account registration and token. Public GitHub repository advisories and
  targeted NVD searches for GoogleTest, mio, GSL and CMake 4.5.1 found no
  matching entries. A complete Conan audit remains unverified.
  [Conan audit documentation][conan-audit] [NVD search API][nvd]
- Removed the native release recipe's Conan 1 generator aliases while keeping
  the CMakeDeps target used by the package smoke test. The locked
  `ms-gsl/5.0.1` recipe still warns about its own aliases. `ms-gsl/4.0.0`
  already emitted the warning on main at lines 595–596, and ConanCenter
  maintainers plan to remove the aliases as they update affected recipes.
  [Baseline C++ run][baseline-cpp] [GSL recipe issue][gsl-legacy]
- The `main` branch publishing requirement remains open. NuGet.org rejected
  the existing credential with HTTP 403 before either Dependabot merge.
  Successful PR packaging verifies the inputs. A package owner must
  configure the NuGet.org policies for the `csharp.yml` and
  `deploy-cpp.yml` GitHub workflows and the `NUGET_USER` variable, or
  replace `NUGET_TOKEN` with a key authorized for both packages. The
  workflow emits that diagnosis on `main`, where successful registry
  publication still needs verification. The latest failure repeats HTTP 403
  on `dc5e843` at full log lines 1669–1670. [Baseline C# run][baseline-csharp]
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
- Requested a read-only ConanCenter advisory feed with a four-package
  reproduction. [Conan #20576][conan-public-audit]
- Added the two v8.0.2 Node.js `Buffer()` warning reproductions to the
  open upstream issue along with the successful, digest-checked workaround.
  [download-artifact #484][buffer]
- Added the intermittent named lookup failure, artifact ID, and workaround
  to the existing availability report. [download-artifact #505][lookup]
- Reported that a successful metadata lookup and listing can precede a
  ZIP endpoint 404. The report includes the hosted recovery and regression
  cases. [download-artifact #505 follow-up][zip-upstream]

[net]: https://learn.microsoft.com/en-us/dotnet/core/compatibility/11
[xunit]: https://xunit.net/docs/getting-started/v3/migration
[coverlet]: https://github.com/coverlet-coverage/coverlet/releases/tag/v10.1.1
[app-insights]: https://github.com/microsoft/ApplicationInsights-dotnet/releases/tag/v3.2.0
[cmake]: https://cmake.org/cmake/help/latest/release/4.0.html
[conan]: https://docs.conan.io/2/changelog.html
[gtest]: https://github.com/google/googletest/releases/tag/v1.18.0
[gsl]: https://github.com/microsoft/GSL/releases
[gcc]: https://gcc.gnu.org/gcc-16/porting_to.html
[clang]: https://github.com/llvm/llvm-project/releases/tag/llvmorg-23.1.7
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
[sanitizer-main]: https://github.com/linksplatform/Memory/pull/136
[merged-checks]: https://github.com/linksplatform/Memory/pull/157/checks?sha=ab9…108
[current-cpp]: https://github.com/linksplatform/Memory/actions/runs/47123629851
[current-deploy]: https://github.com/linksplatform/Memory/actions/runs/47123629941
[merge-cpp]: https://github.com/linksplatform/Memory/actions/runs/47120674777
[merge-interop]: https://github.com/linksplatform/Memory/actions/runs/47120674699
[merge-csharp]: https://github.com/linksplatform/Memory/actions/runs/47120674854
[merge-deploy]: https://github.com/linksplatform/Memory/actions/runs/47120674986
[fixed-csharp]: https://github.com/linksplatform/Memory/actions/runs/47121995887
[fixed-deploy]: https://github.com/linksplatform/Memory/actions/runs/47121996051
[late-pack]: https://github.com/linksplatform/Memory/actions/runs/47124654239/job/144317594174
[ready-csharp]: https://github.com/linksplatform/Memory/actions/runs/47125471415
[ready-deploy]: https://github.com/linksplatform/Memory/actions/runs/47125471423
[main-deploy]: https://github.com/linksplatform/Memory/actions/runs/47121582483
[artifact-advisory]: https://github.com/advisories/GHSA-cxww-7g56-2vh6
[conan-audit]: https://docs.conan.io/2/reference/commands/audit.html
[nvd]: https://nvd.nist.gov/developers/vulnerabilities
[baseline-csharp]: https://github.com/linksplatform/Memory/actions/runs/47115457553
[baseline-cpp]: https://github.com/linksplatform/Memory/actions/runs/47114991033
[rust-close]: https://github.com/linksplatform/mem-rs/issues/56
[rust-audit]: https://github.com/linksplatform/mem-rs/issues/57
[workflows]: https://github.com/linksplatform/Workflows/issues/9#issuecomment-7380401619
[scripts]: https://github.com/linksplatform/Scripts/issues/38#issuecomment-7380401556
[recipe]: https://github.com/linksplatform/conan-center-index/pull/27#issuecomment-7380610826
[conan-public-audit]: https://github.com/conan-io/conan/issues/20576
[buffer]: https://github.com/actions/download-artifact/issues/484#issuecomment-7381015897
[lookup]: https://github.com/actions/download-artifact/issues/505#issuecomment-7381252045
[zip-failed]: https://github.com/linksplatform/Memory/actions/runs/47130596342/job/144338894640
[rest-zip]: https://docs.github.com/rest/actions/artifacts#download-an-artifact
[zip-fix]: https://github.com/actions/download-artifact/pull/506
[zip-recovered]: https://github.com/linksplatform/Memory/actions/runs/47132188081/job/144344597105
[zip-csharp]: https://github.com/linksplatform/Memory/actions/runs/47132188164/job/144344596664
[gsl-legacy]: https://github.com/conan-io/conan-center-index/issues/31362
[zip-upstream]: https://github.com/actions/download-artifact/issues/505#issuecomment-7382357121
