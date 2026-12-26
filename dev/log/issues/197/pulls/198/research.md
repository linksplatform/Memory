# Dependency review for [Memory #197](https://github.com/linksplatform/Memory/issues/197)

Baseline [807e948](https://github.com/linksplatform/Memory/commit/807e94853bb915b83ba2e3c561ac21371a619bda), 2026-12-23. The [follow-up](https://github.com/linksplatform/Memory/issues/197#issuecomment-7995483020) identifies the completed main runs. No required sub-issues were listed.

## Scope, decisions and checks

1. Preserve the merges of #174, #182, #183, #185, #186, #191, #192, #194, #195 and #196. Diagnose the final main results below. Apply the conflicting #188 (DependencyInjection and Logging), #189 (Configuration.Binder and Options.ConfigurationExtensions) and #193 (ProtectedData) together at 11.0.1. Regenerating the whole graph avoids merging incompatible lockfile edits. Verify with locked restores and dual-target tests.
2. Review every .NET project including examples and probes. Share diagnostic pins between the test and benchmark projects and benchmark pins with the heap experiment. Keep these out of the shipped library. Refresh all five existing locks with force evaluation, retaining identical files, and lock the new docs host. Exercise current Reserve and Resize APIs in the heap probes. Check packaging, examples, documentation links and isolated benchmarks.
3. Refresh the complete pinned Python environment from PyPI, then compare a fresh ConanCenter solve with the native lock. Verify installation, builds, sanitizers and interoperability. No separate pyproject, Poetry or uv environment exists.
4. Check every composite and workflow action against GitHub releases and pin updated commits. Move the five Intel matrix entries together, use the image Xcode, and retain all three operating systems. Check workflow triggers, changelog fragments for both release streams and the normal PR matrix.
5. Advance the sole gitlink to the latest released mem-rs commit. Adapt the fixture and documentation to its close semantics, refresh the workspace lock and exercise the scheduled updater with actual write/read operations. Run workspace formatting, lint, tests and cross-language fixtures. There are no separate Terraform, Helm, container or pre-commit manifests.
6. Cover all requested directories and the docs project in weekly Dependabot checks, including independent SDK, Rust toolchain and gitlink checks. [Dependabot](https://docs.github.com/en/code-security/dependabot/ecosystems-supported-by-dependabot/supported-ecosystems-and-repositories) already handles these manifests. [Renovate](https://docs.renovatebot.com/modules/manager/conan/) can scan cpp/conanfile.txt. Keep Dependabot for the listed ecosystems and verify Conan separately with `conan lock create cpp --lockfile="" --lockfile-out=/tmp/newlock --update --build=missing -s:h compiler.cppstd=23` and `cmp cpp/conan.lock /tmp/newlock`.
7. Compare every pin, investigate major changes and constraints, audit the resulting tree and record upstream reports below. See the [update practices](https://github.com/link-assistant/hive-mind/blob/main/docs/DEPENDENCY-UPDATE-BEST-PRACTICES.md) and [PR checks](https://github.com/linksplatform/Memory/pull/198/checks).

## Registry evidence

[Direct, transitive and embedded package tables](registry.md) cover NuGet, Cargo, PyPI and Actions. From the repository root run `python experiments/dependencies/inventory.py` with git history, curl and authenticated gh. It queries NuGet flat-container indexes and package archives, the crates.io sparse index, PyPI JSON and GitHub releases. A dash means absent. The table uses stable releases and excludes yanked crates. The additional pins and moving channels follow.

| Tool or source | Baseline | PR | Latest stable or available channel |
| --- | --- | --- | --- |
| [.NET SDK](https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json) | 11.0.100 | 11.0.101 | 11.0.101 |
| [LTS SDK](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json) | 10.0.x | 10.0.405 | 10.0.405 with runtime 10.0.16 |
| [CPython](https://github.com/actions/python-versions/blob/main/versions-manifest.json) | 3.15.2 | 3.15.3 | 3.15.3 |
| [Rust and Cargo](https://static.rust-lang.org/dist/channel-rust-stable.toml) | 1.100.1 | 1.100.1 | 1.100.1, edition 2024 |
| [mem-rs](https://github.com/linksplatform/mem-rs/releases/tag/v0.9.0) | 66fde55 | 0a5b7b2 | v0.9.0 |
| [ConanCenter gtest](https://conan.io/center/recipes/gtest) | 1.18.0 | 1.18.0 | 1.18.0 |
| [mio](https://conan.io/center/recipes/mio) | cci.20230303 | cci.20230303 | cci.20230303 |
| [ms-gsl](https://conan.io/center/recipes/ms-gsl) | 5.0.1 | 5.0.1 | 5.0.1 |
| [CMake](https://conan.io/center/recipes/cmake) | 4.5.1 | 4.5.1 | 4.5.1 on ConanCenter and PyPI, Kitware 4.5.2 unavailable there |
| [Linux GCC](https://formulae.brew.sh/formula/gcc) | brew gcc | brew gcc | 16.2.0 |
| [Clang and compiler-rt](https://github.com/llvm/llvm-project/releases) | 23 | 23 | 23.1.8 |
| [Intel macOS runner](https://github.com/actions/runner-images/blob/main/images/macos/macos-26-Readme.md) | 15 | 26 | 26 |
| Xcode | 26.3 | image default | 26.6 on this image |
| Linux and Windows runners, MSVC | latest | latest | hosted image defaults |
| [Typst](https://github.com/typst/typst/releases) | 0.15.1 | 0.15.1 | 0.15.1 |
| [Conan index](https://github.com/linksplatform/conan-center-index) | 435ad91 | 435ad91 | 435ad91 |
| [Package icon](https://github.com/linksplatform/Documentation/commits/main/doc/Avatar-rainbow-icon-64x64.png) | 18469f4 | 18469f4 | 18469f4 for this file |
| [Native targets](https://github.com/linksplatform/Files/commits/main/TemplateLibrary.targets) | ed0dc70 | ed0dc70 | ed0dc70 for this file |

## Failure evidence and reproduction

Line numbers refer to the unfiltered output of `gh run view ID --repo linksplatform/Memory --log`.

- [C# main run](https://github.com/linksplatform/Memory/actions/runs/51342370036) lines 798–799. After #182, the library's logging dependency differed from both dependent locks. At the baseline, `dotnet restore csharp --locked-mode` reproduces NU1004. The same failure appears at 51342252508 line 183, 51342270898 and 51342288624 line 798, 51342305484 and 51342352810 line 494. Regenerating the locks fixes the restore while retaining [locked mode](https://learn.microsoft.com/en-us/nuget/consume-packages/package-references-in-project-files#locking-dependencies). The patch fragments cover the missing release notes.
- [C++ job](https://github.com/linksplatform/Memory/actions/runs/51342500064/job/158617070593) had no runner log. GitHub annotated it “The job was not acquired by Runner of type hosted even after multiple attempts”. The other jobs passed. The cancellation cannot be reproduced by installing idna or pip locally. The initial PR matrix ran successfully on macOS 26 Intel.
- [Scheduled Rust update](https://github.com/linksplatform/Memory/actions/runs/50865812887) lines 258 and 286. Check out v0.9.0 in the baseline submodule, run `cargo update --workspace` and `cargo check -p mapped_file_fixture`. E0599 identifies the removed exchange constructors. Reopening 513 words on Linux then showed 4104 bytes instead of 8192. Check the original length before typed access, allow the upstream minimum during use and explicitly close truncated on both paths. Ordinary drop preserves the reservation. The fixture checks four lengths including a trailing zero.
- [First PR benchmark](https://github.com/linksplatform/Memory/actions/runs/51352827103) lines 195–207. Running the isolated Dry job targeting net11.0 throws GetRuntimeVersion for NotRecognized. BenchmarkDotNet 0.15.8 needs the net10.0 target. Keep the current LTS runtime alongside the current SDK and test both frameworks.
- [C# release](https://github.com/linksplatform/Memory/actions/runs/51342370036) lines 572–580 and [native release](https://github.com/linksplatform/Memory/actions/runs/51340829424) line 274 show GH006, also 51342237045 lines 835–843. Branch protection refused the release push. The existing release script fails with configuration instructions. A maintainer must authorize a release App to push to main with Contents write access, configure RELEASE_APP_CLIENT_ID and RELEASE_APP_PRIVATE_KEY, and rerun publication. PR validation cannot prove a protected main push. Leave protection and publication gates intact.

## Compatibility and upstream constraints

- Reviewed [.NET 11 changes](https://github.com/dotnet/docs/blob/main/docs/core/compatibility/11.md), [Roslyn changes](https://github.com/dotnet/roslyn/tree/main/docs/Breaking%20API%20Changes), [ClrMD](https://github.com/microsoft/clrmd) and [TraceEvent 4](https://github.com/microsoft/perfview/releases/tag/v4.0.0). The extensions and system packages converge on 11.0.1. Roslyn 5, ClrMD 4 and TraceEvent 4 are consumed by tools. No direct ClrMD API calls need porting. I found no separate v4 migration guide. TraceEvent's Windows 10 minimum is covered by the hosted runner.
- BenchmarkDotNet pins Perfolizer exactly at 0.6.1. Keep its Pragmastat 3.2.4 pair because independently overriding these causes [runtime binding failures](https://github.com/dotnet/BenchmarkDotNet/issues/3316). [Runtime support report](https://github.com/dotnet/BenchmarkDotNet/issues/3354#issuecomment-7995829222).
- DocFX 2.82.0 CLI bundles YamlDotNet 18.1.0 affected by [GHSA-r5w3-c3gf-w53h](https://github.com/advisories/GHSA-r5w3-c3gf-w53h). Use the same release's managed APIs and lock 18.1.2. This removes the CLI and Spectre.Console.Cli. [Upstream reproduction](https://github.com/dotnet/docfx/pull/11277#issuecomment-7996051268). Roslyn 5.13.0 bundles Microsoft.Build.Locator 1.10.2 inside its separate BuildHost. Project references cannot upgrade that private copy.
- Docfx.Build.SchemaDriven fixes JsonSchema.Net at 8.0.5 due to [licensing](https://github.com/dotnet/docfx/pull/10984#issuecomment-3833753784). Retain its compatible JsonPointer.Net 6 and Json.More.Net 2. The [major release notes](https://github.com/json-everything/json-everything/tree/master/tools/ApiDocsGenerator/release-notes) describe replacing JsonNode with JsonElement, removing pointer indexers and Count, and removing JsonNull.
- [r-efi 7](https://github.com/r-efi/r-efi/blob/main/NEWS.md) replaces the reserved field of MemoryAttributesTable with flags. Only getrandom selects it for the UEFI efi_rng backend. No project code constructs that table.
- Check `cargo metadata --locked --all-features` for ownership. Criterion 0.8.2 requires anes 0.1, itertools 0.13 (also criterion-plot) and walkdir 2. mmap-rs 0.7 requires mach2 0.4, nix 0.30, sysctl 0.6 and windows 0.48. sysctl needs enum-as-inner 0.6, thiserror and its impl 1, and walkdir 2. enum-as-inner, quickcheck_macros and zerocopy-derive still need syn 2 alongside serde_derive's syn 3.
- windows 0.48 requires windows-targets 0.48 and its seven architecture crates. mem-rs uses windows-sys 0.61, also constrained below 0.62 by tempfile and errno. This retains windows-link 0.2 alongside Tokio's 0.101 family. These ranges belong to upstream crates. Cargo removed paste during the update. The fixture declares Rust 1.100. Cargo still warns about the upstream non-root release profile and duplicate homepage. [Workspace warning report](https://github.com/linksplatform/mem-rs/issues/60).
- [Dependabot coverage report](https://github.com/dependabot/dependabot-core/issues/12318#issuecomment-7995862588). [actionlint report](https://github.com/rhysd/actionlint/issues/657#issuecomment-7995897100). Version 1.7.12 still rejects the existing GitHub concurrency queue at csharp.yml line 49 and deploy-cpp.yml line 42. The baseline fails at lines 51 and 42. Removing queueing risks discarding pending releases.

## Local verification

- Release build and locked restores, 416 .NET tests with zero skipped, 94 isolated Dry benchmarks, pack and symbols, three persistence checks, example and probe builds, DocFX warnings as errors and site link checks passed. NuGet transitive audit found no remaining advisory. The private Locator version had no match in the NuGet advisory data.
- Python installation, pip check, pip-audit, Ruff 0.17.8, five release tests, five artifact tests, workflow trigger and source detection checks passed. GitHub Actions advisory ranges did not match the pinned releases.
- Rust formatting, Clippy, 274 tests and cargo audit passed. The audit covered 122 dependencies. All nine writer/reader combinations passed.
- A fresh Conan solve with C++23 reproduced cpp/conan.lock byte for byte. GCC 13.3 Release with optimization disabled for local memory limits passed all three CTest cases. Existing native setter deprecation diagnostics remain. Public NVD searches found no matching advisory for the four locked native dependencies. [Conan audit](https://github.com/conan-io/conan/issues/20576) requires a registered token unavailable here, so provider-specific verification remains blocked.
