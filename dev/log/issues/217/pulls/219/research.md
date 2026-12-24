# [Issue 217](https://github.com/linksplatform/Memory/issues/217) dependency review

The [issue comment](https://github.com/linksplatform/Memory/issues/217#issuecomment-8040335580) records the first completed main checks. The issue API returned zero sub-issues. The conversation, inline comments and reviews on [PR 219](https://github.com/linksplatform/Memory/pull/219) were empty at intake.

The issue baseline is 3256709. During verification [PR 218](https://github.com/linksplatform/Memory/pull/218) merged as 5060737. Its Acornima and IdentityModel changes matched the independently regenerated lockfiles. Merge 3ad6434 incorporates that history, including both release fragments, the Rust update, four additional .NET locks, Dependabot coverage and runner recovery. Only the two generated PR placeholders conflicted. Both are removed. Compare [all changes since issue creation](https://github.com/linksplatform/Memory/compare/3256709...issue-217-0f40325c3fa2) with the narrower PR diff.

## Requirements, approach and evidence

1. **.NET**. Compare every project, shared props and embedded build host against NuGet. Update Acornima and Microsoft.IdentityModel.Abstractions together with all consumers. Re-evaluate the six original locks and four new ones with `dotnet restore --force-evaluate`. Keep identical results. Move the function example to .NET 11, removing three redundant resolved dependencies. The [.NET 11 release](https://github.com/dotnet/core/blob/main/release-notes/11.0/11.0.1/11.0.1.md) and [migration notes](https://learn.microsoft.com/en-us/dotnet/core/compatibility/11) describe BigInteger floating-point conversion changes. The example uses integer powers exclusively. The library and tests retain LTS coverage. CI now restores and builds standalone probes and the example on Linux with locked mode and transitive auditing.
2. **Python**. Resolve both pinned environments together on 3.15.3 and check installed requirements. All entries matched PyPI. Set Ruff's target to 3.15. Pin the CodeQL extractor to the latest 3.13 patch until [the built-in _json fix](https://github.com/github/codeql/issues/23293) ships in 2.28. No pyproject, Poetry or uv lock exists.
3. **Actions and tools**. Compare all 18 workflows and three composites. All 12 external action repository tags resolved to the pinned commits. The [actionlint image](https://hub.docker.com/r/rhysd/actionlint/tags) digest matches 1.7.12. Local references track this commit. CodeQL publishes CLI bundles and multiple action majors in the same feed. Select the greatest stable action version and group both steps. Pin Doxygen and ShellCheck using upstream archive digests. Replace the documentation image's apt install and check both tools in their actual CI jobs.
4. **Rust**. Use 1.101.0, fixture floor 1.101 and edition 2024. The workspace has only a path dependency. Run `cargo update` and inspect the all-feature graph with `cargo tree --target all --all-features -d`. Cargo changed zero packages. Run formatting, tests and Clippy with one build job. The independently released submodule owns its own minimum Rust version and dependency constraints.
5. **Infrastructure and native code**. Run `git submodule update --remote rust` and compare against the mem-rs release. The gitlink is current. Regenerate the Conan lock without an input lock using `conan lock create cpp --lockfile="" --lockfile-out=/tmp/newlock --update --build=missing -s:h compiler.cppstd=23`. Byte comparison passed. CMake requires 4.5 and builds C++23. No separate Terraform, Helm, pre-commit or Dockerfile manifest exists.
6. **Ongoing coverage**. Weekly Dependabot covers NuGet at root, csharp and all ten project directories, dotnet-sdk, both pip directories, workflows and composites, both Cargo manifests, rust-toolchain and gitsubmodule. The [Renovate Conan manager](https://docs.renovatebot.com/modules/manager/conan/) supports conanfile.txt if a second service is desired. Use the existing Conan solver for revision verification. [Dependabot tracking](https://github.com/dependabot/dependabot-core/issues/12318#issuecomment-7995862588).
7. **Inventory, migrations and audit**. Follow the [update practices](https://github.com/link-assistant/hive-mind/blob/main/docs/DEPENDENCY-UPDATE-BEST-PRACTICES.md). Run `python experiments/dependencies/inventory.py 3256709` with git history, curl and gh to reproduce the [registry tables](registry.md). The sources are NuGet flat-container indexes and archives, PyPI JSON, the Cargo sparse index and GitHub releases. No direct package major changed. The previous script looked up a deleted CLI manifest at the new baseline and missed scripts, experiment locks and digest pins. The offline regression suite verifies both requirements files and mixed release feeds.

## Additional registry checks on 2026-12-24

| Component and source | 3256709 | Integrated | Latest stable or image selection |
| --- | --- | --- | --- |
| [.NET SDK](https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json) | 11.0.101 | 11.0.101 | 11.0.101 |
| [LTS SDK](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json) | 10.0.405 | 10.0.405 | 10.0.405 |
| [Python](https://github.com/actions/python-versions/blob/main/versions-manifest.json) | 3.15.3 | 3.15.3 | 3.15.3 |
| CodeQL Python | 3.13 | 3.13.18 | 3.13.18 on supported line |
| [CodeQL CLI](https://github.com/github/codeql-action/releases/tag/v4.39.7) | 2.27.7 | 2.27.7 | 2.27.7 |
| [ShellCheck](https://github.com/koalaman/shellcheck/releases) | image 0.11.0 | 0.12.0 | 0.12.0 |
| [Doxygen](https://github.com/doxygen/doxygen/releases) | apt 1.9.8 | 1.18.0 | 1.18.0 |
| [Typst](https://github.com/typst/typst/releases) | 0.15.1 | 0.15.1 | 0.15.1 |
| [Gitleaks](https://github.com/gitleaks/gitleaks/releases) | 8.30.1 | 8.30.1 | 8.30.1 |
| [Lychee](https://github.com/lycheeverse/lychee/releases) | 0.24.2 | 0.24.2 | 0.24.2 |
| [OSV Scanner](https://github.com/google/osv-scanner/releases) | 2.8.1 | 2.8.1 | 2.8.1 |
| [Rust and Cargo](https://static.rust-lang.org/dist/channel-rust-stable.toml) | 1.100.1 | 1.101.0 | 1.101.0 |
| [mem-rs](https://github.com/linksplatform/mem-rs/releases/tag/v0.9.0) | 0a5b7b2 | 0a5b7b2 | 0.9.0 |
| [gtest](https://conan.io/center/recipes/gtest) | 1.18.0 | 1.18.0 | 1.18.0 |
| [mio](https://conan.io/center/recipes/mio) | cci.20230303 | cci.20230303 | cci.20230303 |
| [ms-gsl](https://conan.io/center/recipes/ms-gsl) | 5.0.1 | 5.0.1 | 5.0.1 |
| [CMake](https://conan.io/center/recipes/cmake) | 4.5.1 | 4.5.1 | 4.5.1 on ConanCenter and PyPI, Kitware 4.5.2 unavailable there |
| [Clang and compiler-rt](https://github.com/llvm/llvm-project/releases) | 23 | 23 | 23.1.8 |
| [Ubuntu docs image](https://github.com/actions/runner-images/blob/main/images/ubuntu/Ubuntu2604-Readme.md) | 24.04 | 26.04 | 26.04 |
| [GCC](https://formulae.brew.sh/formula/gcc) | 15 | 15 | 16.2.0, see below |
| [Intel macOS and Xcode](https://github.com/actions/runner-images/blob/main/images/macos/macos-26-Readme.md) | 26 | 26 | 26 with Xcode 26.6 |
| Windows, MSVC and floating Linux jobs | latest | latest | hosted defaults, Conan MSVC 195 |
| [Conan index](https://github.com/linksplatform/conan-center-index) | 435ad91 | 435ad91 | 435ad91 |
| [Package icon](https://github.com/linksplatform/Documentation/commits/main/doc/Avatar-rainbow-icon-64x64.png) | 18469f4 | 18469f4 | 18469f4 |
| [Native targets](https://github.com/linksplatform/Files/commits/main/TemplateLibrary.targets) | ed0dc70 | ed0dc70 | ed0dc70 |

## Constraints and upstream work

- [Ubuntu 26.04](https://packages.ubuntu.com/resolute/g++-16) only offers the March prerelease snapshot for GCC 16. The hosted compiler is 15. The [prior Homebrew attempt](../../../213/pulls/214/README.md) reported reduced sandboxing. Keep the supported compiler and matching profile. The stable GCC 16.2 upgrade remains outstanding.
- BenchmarkDotNet 0.15.8 isolates jobs on [net10.0](https://github.com/dotnet/BenchmarkDotNet/issues/3354#issuecomment-7995829222) and requires exactly Perfolizer 0.6.1. Preserve its Pragmastat 3.2.4 ABI due to [binding errors](https://github.com/dotnet/BenchmarkDotNet/issues/3316).
- DocFX fixes JsonSchema.Net at [8.0.5 for licensing](https://github.com/dotnet/docfx/pull/10984#issuecomment-3833753784). JsonPointer.Net 6 and Json.More.Net 2 belong to that API generation. Keep the [managed DocFX host](https://github.com/dotnet/docfx/pull/11277#issuecomment-7996051268) with patched YamlDotNet. Roslyn's private BuildHost bundles Locator 1.10.2. [Reported the manifest and reproduction](https://github.com/dotnet/roslyn/issues/86967).
- Criterion and criterion-plot constrain anes 0.1, itertools 0.13 and walkdir 2. mmap-rs requires mach2 0.4, nix 0.30, sysctl 0.6 and windows 0.48. The latter requires windows-targets 0.48 and its seven architecture packages. sysctl keeps enum-as-inner 0.6, thiserror and thiserror-impl 1 and walkdir 2. Macro consumers including quickcheck_macros and zerocopy-derive retain syn 2 alongside syn 3. The mem-rs, tempfile, errno and winapi-util ranges keep windows-sys 0.61 and windows-link 0.2 alongside the 0.101 family. [Windows migration proposal](https://github.com/linksplatform/mem-rs/issues/61) and [workspace metadata report](https://github.com/linksplatform/mem-rs/issues/60).
- Actionlint still needs compatibility handling for [queue](https://github.com/rhysd/actionlint/issues/657#issuecomment-7995897100), [runner labels](https://github.com/rhysd/actionlint/issues/682), [local references](https://github.com/rhysd/actionlint/issues/711) and [workflow filters](https://github.com/rhysd/actionlint/issues/83#issuecomment-8040498080). Conan 2.36.0 still iterates only requires at audit.py line 146. Keep the [full SBOM check](https://github.com/conan-io/conan/issues/20669) to include CMake.

## Verification and remaining blockers

- Release build, 438 tests with no skips, package and symbols, ten locked projects, 94 Dry benchmarks, function and persistence examples, DocFX and links passed. The local benchmark worker lacked elevated priority, so no performance conclusions are drawn. NuGet transitive audit found no vulnerabilities.
- Python 3.15.3 installation, pip check, pip-audit, 20 unit tests, Ruff, ShellCheck, both zizmor passes and workflow and runner regressions passed. The GitHub Actions advisory search found no affected pins. The PR audit includes OSV Scanner and dependency review.
- Rust formatting, 274 tests, all-target Clippy and cargo audit of 122 dependencies passed. Release C++ with local optimization disabled passed three CTests. All nine writer and reader combinations passed. OSV querybatch returned four empty results for gtest 063de7e9578f82b369302001269680b4b1553359, ms-gsl fbd20b8e8c52cba04dbc869cc9068a7800a5665d, mio 8b6b7d878c89e81614d05edca7936de41ccdd2da and CMake 2803b0fd98c2b0e000d36ef834cf5c2d4992e653.
- [Runner recovery](https://github.com/linksplatform/Memory/actions/runs/51629943695) had no job log. Its startup annotation rejected the adjacent plus signs in the C++ workflow name. Both sides now use Cpp. The invalid-run-filter regression and [main recovery](https://github.com/linksplatform/Memory/actions/runs/51635570341) passed.
- In `gh run view ID --log`, 51629362430 line 363 and [51635523562](https://github.com/linksplatform/Memory/actions/runs/51635523562) line 169 require CONAN_AUDIT_PROVIDER_TOKEN_CONANCENTER. The provider audit remains blocked pending registration and a repository secret. PRs validate the inventory without credentials.
- Runs 51618386705 and 51618386640 lines 271 and 278, then [C#](https://github.com/linksplatform/Memory/actions/runs/51635523661) and [C++](https://github.com/linksplatform/Memory/actions/runs/51635523670) lines 273 and 280 show GH006. The protected main push allowlist has no App. A maintainer must authorize a release App with Contents write, set RELEASE_APP_CLIENT_ID and RELEASE_APP_PRIVATE_KEY and rerun publication. Release preparation stays gated to trusted main. See the [PR checks](https://github.com/linksplatform/Memory/pull/219/checks).
