<!-- markdownlint-disable MD043 -->
<!-- markdownlint-configure-file { "MD013": { "tables": false } } -->

# Locked dependency inventory

Registry responses and lockfiles captured on 2026-12-03. For direct
starting versions, see [research.md](research.md). The original C# and
Python projects had no committed lockfiles. The Rust upstream column
shows the unchanged lock carried by the latest available release.

## NuGet project locks

| Package | PR pin or lock | Latest stable |
| --- | --- | --- |
| Azure.Core | 1.65.0 | 1.65.0 |
| Azure.Monitor.OpenTelemetry.Exporter | 1.10.0 | 1.10.0 |
| coverlet.MTP | 10.1.1 | 10.1.1 |
| Microsoft.ApplicationInsights | 3.2.0 | 3.2.0 |
| Microsoft.Bcl.AsyncInterfaces | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.Configuration | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.Configuration.Binder | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.Configuration.EnvironmentVariables | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.Configuration.FileExtensions | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.Configuration.Json | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.DependencyInjection | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.FileProviders.Physical | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.FileSystemGlobbing | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.Logging | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.Logging.Configuration | 11.0.0 | 11.0.0 |
| Microsoft.Extensions.Options.ConfigurationExtensions | 11.0.0 | 11.0.0 |
| Microsoft.Identity.Client | 4.93.0 | 4.93.0 |
| Microsoft.Identity.Client.Extensions.Msal | 4.93.0 | 4.93.0 |
| Microsoft.IdentityModel.Abstractions | 8.25.0 | 8.25.0 |
| Microsoft.Testing.Extensions.Telemetry | 2.5.3 | 2.5.3 |
| Microsoft.Testing.Extensions.TrxReport.Abstractions | 2.5.3 | 2.5.3 |
| Microsoft.Testing.Platform | 2.5.3 | 2.5.3 |
| Microsoft.Testing.Platform.MSBuild | 2.5.3 | 2.5.3 |
| Microsoft.Win32.Registry | 5.0.0 | 5.0.0 |
| OpenTelemetry | 1.21.0 | 1.21.0 |
| OpenTelemetry.Api | 1.21.0 | 1.21.0 |
| OpenTelemetry.Api.ProviderBuilderExtensions | 1.21.0 | 1.21.0 |
| OpenTelemetry.Extensions.Hosting | 1.21.0 | 1.21.0 |
| OpenTelemetry.PersistentStorage.Abstractions | 1.2.0 | 1.2.0 |
| OpenTelemetry.PersistentStorage.FileSystem | 1.2.0 | 1.2.0 |
| Platform.Collections | 0.4.0 | 0.4.0 |
| Platform.Converters | 0.4.0 | 0.4.0 |
| Platform.Disposables | 0.4.0 | 0.4.0 |
| Platform.Exceptions | 0.5.0 | 0.5.0 |
| Platform.Interfaces | 0.5.0 | 0.5.0 |
| Platform.IO | 0.5.1 | 0.5.1 |
| Platform.Numbers | 0.9.0 | 0.9.0 |
| Platform.Random | 0.3.0 | 0.3.0 |
| Platform.Ranges | 0.5.0 | 0.5.0 |
| Platform.Reflection | 0.7.0 | 0.7.0 |
| Platform.Threading | 0.5.0 | 0.5.0 |
| Platform.Unsafe | 0.6.2 | 0.6.2 |
| System.ClientModel | 1.17.0 | 1.17.0 |
| System.Memory.Data | 11.0.0 | 11.0.0 |
| System.Security.AccessControl | 6.0.1 | 6.0.1 |
| System.Security.Cryptography.ProtectedData | 11.0.0 | 11.0.0 |
| xunit.analyzers | 2.3.0 | 2.3.0 |
| xunit.v3 | 4.0.3 | 4.0.3 |
| xunit.v3.assert | 4.0.3 | 4.0.3 |
| xunit.v3.common | 4.0.3 | 4.0.3 |
| xunit.v3.core.mtp-v2 | 4.0.3 | 4.0.3 |
| xunit.v3.extensibility.core | 4.0.3 | 4.0.3 |
| xunit.v3.mtp-v2 | 4.0.3 | 4.0.3 |
| xunit.v3.runner.common | 4.0.3 | 4.0.3 |
| xunit.v3.runner.inproc.console | 4.0.3 | 4.0.3 |

## Bundled DocFX dependencies

DocFX 2.81.0 bundles these package versions in its tool distribution.
The SDK's tool manifest pins the distribution. Individual bundle entries
follow the [DocFX upstream dependencies][docfx] and cannot be changed in
the manifest. The comparison uses the [NuGet registry][nuget-index].

| Package | Bundled version | Latest stable |
| --- | --- | --- |
| Acornima | 1.7.0 | 1.9.2 |
| HtmlAgilityPack | 1.13.0 | 1.13.1 |
| Humanizer.Core | 3.0.1 | 3.0.10 |
| ICSharpCode.Decompiler | 11.1.0.9782 | 11.2.0.10050 |
| Jint | 4.16.3 | 4.18.2 |
| Json.More.Net | 2.2.0 | 3.1.0 |
| JsonPointer.Net | 6.0.1 | 7.1.0 |
| JsonSchema.Net | 8.0.5 | 9.7.1 |
| Markdig | 1.4.0 | 1.6.0 |
| Microsoft.Bcl.AsyncInterfaces | 10.0.10 | 11.0.0 |
| Microsoft.Build.Framework | 18.9.6 | 18.12.2 |
| Microsoft.Build.Locator | 1.10.2 | 1.11.2 |
| Microsoft.Build | 18.9.6 | 18.12.2 |
| Microsoft.CodeAnalysis.CSharp.Workspaces | 5.11.0-1.26425.128 | 5.12.0 |
| Microsoft.CodeAnalysis.CSharp | 5.11.0-1.26425.128 | 5.12.0 |
| Microsoft.CodeAnalysis.Common | 5.11.0-1.26425.128 | 5.12.0 |
| Microsoft.CodeAnalysis.VisualBasic.Workspaces | 5.11.0-1.26425.128 | 5.12.0 |
| Microsoft.CodeAnalysis.VisualBasic | 5.11.0-1.26425.128 | 5.12.0 |
| Microsoft.CodeAnalysis.Workspaces.Common | 5.11.0-1.26425.128 | 5.12.0 |
| Microsoft.CodeAnalysis.Workspaces.MSBuild | 5.11.0-1.26425.128 | 5.12.0 |
| Microsoft.NET.StringTools | 18.9.6 | 18.12.2 |
| Microsoft.Playwright | 1.63.0 | 1.65.2 |
| Microsoft.VisualStudio.SolutionPersistence | 1.0.52 | 1.0.52 |
| Newtonsoft.Json | 13.0.4 | 13.0.4 |
| PdfPig | 0.1.16 | 0.1.16 |
| PlantUml.Net | 1.4.80 | 1.4.80 |
| Spectre.Console.Ansi | 0.57.2 | 0.57.2 |
| Spectre.Console.Cli | 0.55.0 | 0.57.2 |
| Spectre.Console | 0.57.2 | 0.57.2 |
| Stubble.Core | 1.10.8 | 1.10.8 |
| System.Composition.AttributedModel | 10.0.12 | 11.0.0 |
| System.Composition.Convention | 10.0.12 | 11.0.0 |
| System.Composition.Hosting | 10.0.12 | 11.0.0 |
| System.Composition.Runtime | 10.0.12 | 11.0.0 |
| System.Composition.TypedParts | 10.0.12 | 11.0.0 |
| System.Composition | 10.0.12 | 11.0.0 |
| System.Configuration.ConfigurationManager | 10.0.8 | 11.0.0 |
| System.Diagnostics.EventLog | 10.0.8 | 11.0.0 |
| System.Reflection.MetadataLoadContext | 10.0.8 | 11.0.0 |
| System.Security.Cryptography.ProtectedData | 10.0.8 | 11.0.0 |
| YamlDotNet | 18.1.0 | 18.1.0 |

## Python tools

| Package | PR pin or lock | Latest stable |
| --- | --- | --- |
| certifi | 2026.11.20 | 2026.11.20 |
| charset-normalizer | 3.5.3 | 3.5.3 |
| cmake | 4.5.1 | 4.5.1 |
| colorama | 0.4.6 | 0.4.6 |
| conan | 2.35.0 | 2.35.0 |
| distro | 1.9.0 | 1.9.0 |
| fasteners | 0.20 | 0.20 |
| idna | 3.20 | 3.20 |
| Jinja2 | 3.1.6 | 3.1.6 |
| MarkupSafe | 3.0.4 | 3.0.4 |
| patch-ng | 1.19.1 | 1.19.1 |
| pip | 26.3 | 26.3 |
| PyYAML | 6.0.4 | 6.0.4 |
| requests | 2.34.2 | 2.34.2 |
| truststore | 0.10.5 | 0.10.5 |
| urllib3 | 2.8.0 | 2.8.0 |

## Hosted C++ toolchains

CI uses the Linux [Homebrew formula registry][brew-registry] for GCC and the
signed [LLVM Ubuntu stable package channel][llvm-apt] for Clang and its
sanitizer runtime. These are distribution-managed channels. The table
records versions actually installed on the Linux runners. Windows uses
the Visual Studio toolset already on the [hosted image][windows-image].
The upstream compiler patch and runner packages ship on separate schedules.

| Tool or system package | Previous CI | Resolved in CI | Latest stable in its channel |
| --- | --- | --- | --- |
| GCC | 15.2.0 | 16.2.0 | 16.2.0 |
| GNU binutils | Hosted | 2.47 | 2.47 |
| gmp | Hosted | 6.3.0 | 6.3.0 |
| isl | Hosted | 0.28 | 0.28 |
| libmpc | Hosted | 1.4.1 | 1.4.1 |
| lz4 | Hosted | 1.11.1 | 1.11.1 |
| mpfr | Hosted | 4.2.2 | 4.2.2 |
| xz | Hosted | 5.8.4 | 5.8.4 |
| zlib-ng-compat | Hosted | 2.3.3_1 | 2.3.3_1 |
| zstd | Hosted | 1.6.0 | 1.6.0 |
| Clang | 21.1.8 | 23.1.7 | 23.1.7 |
| libclang-common-23-dev | Hosted | 23.1.7 | 23.1.7 |
| libclang-cpp23 | Hosted | 23.1.7 | 23.1.7 |
| libclang-rt-23-dev | Hosted | 23.1.7 | 23.1.7 |
| libclang1-23 | Hosted | 23.1.7 | 23.1.7 |
| libllvm23 | Hosted | 23.1.7 | 23.1.7 |
| llvm-23-linker-tools | Hosted | 23.1.7 | 23.1.7 |
| Visual Studio / MSVC | 18.12 / 19.52 | 18.12.1 / 19.52.37029.0 | [18.12.1 on the Visual Studio channel][vs-release] |
| GitHub CLI | Hosted | 2.106.0 | 2.106.0 |

## Rust workspace and upstream release

| Package | Workspace lock | Upstream v0.8.0 lock | Latest stable | Reason for older workspace entry |
| --- | --- | --- | --- | --- |
| aho-corasick | 1.1.5 | 1.1.4 | 1.1.5 | — |
| alloca | 0.4.0 | 0.4.0 | 0.4.0 | — |
| allocator-api2 | 0.4.0 | 0.4.0 | 0.4.0 | — |
| anes | 0.1.6 | 0.1.6 | 0.2.1 | Current compatible ranges from criterion. |
| anstyle | 1.0.15 | 1.0.14 | 1.0.15 | — |
| anyhow | — | 1.0.102 | 1.0.105 | Removed from the regenerated workspace graph. |
| autocfg | 1.5.1 | 1.5.0 | 1.5.1 | — |
| bitflags | 2.13.2 | 2.11.0 | 2.13.2 | — |
| bumpalo | 3.20.4 | 3.20.2 | 3.20.4 | — |
| bytemuck | 1.25.2 | 1.25.2 | 1.25.2 | — |
| byteorder | 1.5.1 | 1.5.0 | 1.5.1 | — |
| bytes | 1.12.2 | 1.12.2 | 1.12.2 | — |
| cast | 0.3.0 | 0.3.0 | 0.3.0 | — |
| cc | 1.12.0 | 1.2.60 | 1.12.0 | — |
| cfg-if | 1.0.5 | 1.0.4 | 1.0.5 | — |
| cfg_aliases | 0.2.2 | 0.2.2 | 0.2.2 | — |
| ciborium | 0.2.2 | 0.2.2 | 0.2.2 | — |
| ciborium-io | 0.2.2 | 0.2.2 | 0.2.2 | — |
| ciborium-ll | 0.2.2 | 0.2.2 | 0.2.2 | — |
| clap | 4.6.10 | 4.6.0 | 4.6.10 | — |
| clap_builder | 4.6.10 | 4.6.0 | 4.6.10 | — |
| clap_lex | 1.1.2 | 1.1.0 | 1.1.2 | — |
| combine | 4.6.9 | 4.6.9 | 4.6.9 | — |
| criterion | 0.8.2 | 0.8.2 | 0.8.2 | — |
| criterion-plot | 0.8.2 | 0.8.2 | 0.8.2 | — |
| crossbeam-deque | 0.8.8 | 0.8.6 | 0.8.8 | — |
| crossbeam-epoch | 0.9.21 | 0.9.18 | 0.9.21 | — |
| crossbeam-utils | 0.8.23 | 0.8.21 | 0.8.23 | — |
| crunchy | 0.2.4 | 0.2.4 | 0.2.4 | — |
| either | 1.19.0 | 1.15.0 | 1.19.0 | — |
| enum-as-inner | 0.6.1 | 0.6.1 | 0.7.0 | Current compatible ranges from sysctl. |
| env_filter | 2.1.0 | 1.0.1 | 2.1.0 | — |
| env_logger | 0.11.12 | 0.11.10 | 0.11.12 | — |
| equivalent | — | 1.0.2 | 1.0.3 | Removed from the regenerated workspace graph. |
| errno | 0.3.15 | 0.3.14 | 0.3.15 | — |
| fastrand | 2.5.0 | 2.4.1 | 2.5.0 | — |
| find-msvc-tools | 0.1.16 | 0.1.9 | 0.1.16 | — |
| foldhash | — | 0.1.5 | 0.2.0 | Removed from the regenerated workspace graph. |
| futures-core | 0.3.34 | — | 0.3.34 | — |
| futures-task | 0.3.34 | — | 0.3.34 | — |
| futures-util | 0.3.34 | — | 0.3.34 | — |
| getrandom | 0.4.3 | 0.4.2 | 0.4.3 | — |
| half | 2.7.1 | 2.7.1 | 2.7.1 | — |
| hashbrown | — | 0.15.5, 0.17.0 | 0.17.2 | Removed from the regenerated workspace graph. |
| heck | 0.5.0 | 0.5.0 | 0.5.0 | — |
| id-arena | — | 2.3.0 | 2.3.0 | Removed from the regenerated workspace graph. |
| indexmap | — | 2.14.0 | 2.14.2 | Removed from the regenerated workspace graph. |
| itertools | 0.13.0 | 0.13.0 | 0.15.0 | Current compatible ranges from criterion, criterion-plot. |
| itoa | 1.0.19 | 1.0.18 | 1.0.19 | — |
| js-sys | 0.3.107 | 0.3.95 | 0.3.107 | — |
| leb128fmt | — | 0.1.0 | 0.1.0 | Removed from the regenerated workspace graph. |
| libc | 0.2.191 | 0.2.184 | 0.2.191 | — |
| linux-raw-sys | 0.12.1 | 0.12.1 | 0.12.1 | — |
| log | 0.4.35 | 0.4.29 | 0.4.35 | — |
| mach2 | 0.4.3 | 0.4.3 | 0.8.0 | Current compatible ranges from mmap-rs. |
| memchr | 2.8.3 | 2.8.0 | 2.8.3 | — |
| memmap2 | 0.9.12 | 0.9.10 | 0.9.12 | — |
| mmap-rs | 0.7.0 | 0.7.0 | 0.7.0 | — |
| nix | 0.30.1 | 0.30.1 | 0.32.0 | mmap-rs 0.7.0 requires the 0.30 API. |
| num-traits | 0.2.19 | 0.2.19 | 0.2.19 | — |
| once_cell | 1.21.4 | 1.21.4 | 1.21.4 | — |
| oorandom | 11.1.5 | 11.1.5 | 11.1.5 | — |
| page_size | 0.6.0 | 0.6.0 | 0.6.0 | — |
| paste | 1.0.15 | 1.0.15 | 1.0.15 | — |
| pin-project-lite | 0.2.19 | 0.2.17 | 0.2.19 | — |
| plotters | 0.3.7 | 0.3.7 | 0.3.7 | — |
| plotters-backend | 0.3.7 | 0.3.7 | 0.3.7 | — |
| plotters-svg | 0.3.7 | 0.3.7 | 0.3.7 | — |
| prettyplease | — | 0.2.37 | 0.3.0 | Removed from the regenerated workspace graph. |
| proc-macro2 | 1.0.107 | 1.0.106 | 1.0.107 | — |
| quickcheck | 1.1.0 | 1.1.0 | 1.1.0 | — |
| quickcheck_macros | 1.2.0 | 1.2.0 | 1.2.0 | — |
| quote | 1.0.47 | 1.0.45 | 1.0.47 | — |
| r-efi | 6.0.0 | 6.0.0 | 7.2.0 | Current compatible ranges from getrandom. |
| rand | 0.10.4 | 0.10.1 | 0.10.4 | — |
| rand_core | 0.10.1 | 0.10.0 | 0.10.1 | — |
| rayon | 1.12.0 | 1.11.0 | 1.12.0 | — |
| rayon-core | 1.13.0 | 1.13.0 | 1.13.0 | — |
| regex | 1.13.2 | 1.12.3 | 1.13.2 | — |
| regex-automata | 0.4.19 | 0.4.14 | 0.4.19 | — |
| regex-syntax | 0.8.12 | 0.8.10 | 0.8.12 | — |
| rustix | 1.1.6 | 1.1.4 | 1.1.6 | — |
| rustversion | 1.0.23 | 1.0.22 | 1.0.23 | — |
| same-file | 1.0.6 | 1.0.6 | 1.0.6 | — |
| semver | — | 1.0.28 | 1.0.28 | Removed from the regenerated workspace graph. |
| serde | 1.0.229 | 1.0.228 | 1.0.229 | — |
| serde_core | 1.0.229 | 1.0.228 | 1.0.229 | — |
| serde_derive | 1.0.229 | 1.0.228 | 1.0.229 | — |
| serde_json | 1.0.154 | 1.0.149 | 1.0.154 | — |
| shlex | 2.0.1 | 1.3.0 | 2.0.1 | — |
| slab | 0.4.12 | — | 0.4.12 | — |
| syn | 2.0.119, 3.0.10 | 2.0.117 | 3.0.10 | Some proc macros use 2.x; other macros use the current 3.x. |
| sysctl | 0.6.0 | 0.6.0 | 0.7.1 | Current compatible ranges from mmap-rs. |
| tempfile | 3.27.0 | 3.27.0 | 3.27.0 | — |
| thiserror | 1.0.69, 2.0.21 | 1.0.69, 2.0.18 | 2.0.21 | mmap-rs still requires the 1.x API for one resolution. |
| thiserror-impl | 1.0.69, 2.0.21 | 1.0.69, 2.0.18 | 2.0.21 | thiserror 1.0.69 requires its matching macro release. |
| tinytemplate | 1.2.1 | 1.2.1 | 1.2.1 | — |
| tokio | 1.54.1 | 1.51.1 | 1.54.1 | — |
| tokio-macros | 2.7.2 | 2.7.0 | 2.7.2 | — |
| unicode-ident | 1.0.27 | 1.0.24 | 1.0.27 | — |
| unicode-xid | — | 0.2.6 | 0.2.6 | Removed from the regenerated workspace graph. |
| walkdir | 2.5.1 | 2.5.0 | 2.5.1 | — |
| wasip2 | — | 1.0.1+wasi-0.2.4 | 2.0.1+wasi-0.2.12 | Removed from the regenerated workspace graph. |
| wasip3 | — | 0.4.0+wasi-0.3.0-rc-2026-01-06 | 0.10.0+wasi-0.3.2 | Removed from the regenerated workspace graph. |
| wasm-bindgen | 0.2.130 | 0.2.118 | 0.2.130 | — |
| wasm-bindgen-macro | 0.2.130 | 0.2.118 | 0.2.130 | — |
| wasm-bindgen-macro-support | 0.2.130 | 0.2.118 | 0.2.130 | — |
| wasm-bindgen-shared | 0.2.130 | 0.2.118 | 0.2.130 | — |
| wasm-encoder | — | 0.244.0 | 0.264.0 | Removed from the regenerated workspace graph. |
| wasm-metadata | — | 0.244.0 | 0.264.0 | Removed from the regenerated workspace graph. |
| wasmparser | — | 0.244.0 | 0.264.0 | Removed from the regenerated workspace graph. |
| web-sys | 0.3.107 | 0.3.95 | 0.3.107 | — |
| widestring | 1.2.1 | 1.2.1 | 1.2.1 | — |
| winapi | 0.3.9 | 0.3.9 | 0.3.9 | — |
| winapi-i686-pc-windows-gnu | 0.4.0 | 0.4.0 | 0.4.0 | — |
| winapi-util | 0.1.11 | 0.1.11 | 0.1.11 | — |
| winapi-x86_64-pc-windows-gnu | 0.4.0 | 0.4.0 | 0.4.0 | — |
| windows | 0.48.0 | 0.48.0 | 0.101.0 | Current compatible ranges from mmap-rs. |
| windows-link | 0.2.1 | 0.2.1 | 0.101.0 | Current compatible ranges from windows-sys. |
| windows-sys | 0.61.2 | 0.61.2 | 0.101.0 | platform-mem and its current dependencies select 0.61. |
| windows-targets | 0.48.5 | 0.48.5 | 0.53.5 | Current compatible ranges from windows. |
| windows_aarch64_gnullvm | 0.48.5 | 0.48.5 | 0.53.1 | Current compatible ranges from windows-targets. |
| windows_aarch64_msvc | 0.48.5 | 0.48.5 | 0.53.1 | Current compatible ranges from windows-targets. |
| windows_i686_gnu | 0.48.5 | 0.48.5 | 0.53.1 | Current compatible ranges from windows-targets. |
| windows_i686_msvc | 0.48.5 | 0.48.5 | 0.53.1 | Current compatible ranges from windows-targets. |
| windows_x86_64_gnu | 0.48.5 | 0.48.5 | 0.53.1 | Current compatible ranges from windows-targets. |
| windows_x86_64_gnullvm | 0.48.5 | 0.48.5 | 0.53.1 | Current compatible ranges from windows-targets. |
| windows_x86_64_msvc | 0.48.5 | 0.48.5 | 0.53.1 | Current compatible ranges from windows-targets. |
| wit-bindgen | — | 0.46.0, 0.51.0 | 0.64.0 | Removed from the regenerated workspace graph. |
| wit-bindgen-core | — | 0.51.0 | 0.64.0 | Removed from the regenerated workspace graph. |
| wit-bindgen-rust | — | 0.51.0 | 0.64.0 | Removed from the regenerated workspace graph. |
| wit-bindgen-rust-macro | — | 0.51.0 | 0.64.0 | Removed from the regenerated workspace graph. |
| wit-component | — | 0.244.0 | 0.264.0 | Removed from the regenerated workspace graph. |
| wit-parser | — | 0.244.0 | 0.264.0 | Removed from the regenerated workspace graph. |
| zerocopy | 0.8.66 | 0.8.48 | 0.8.66 | — |
| zerocopy-derive | 0.8.66 | 0.8.48 | 0.8.66 | — |
| zmij | 1.0.23 | 1.0.21 | 1.0.23 | — |

Registry sources: [NuGet flat-container][nuget], [PyPI JSON API][pypi],
and [crates.io sparse index][cargo]. Versions omit prereleases and
yanked releases.

The Rust resolutions that differ from current releases reflect ranges
owned by the corresponding upstream crates. Their current published
parents remain in the workspace lock. Moving beyond those ranges needs
compatible releases from those parents. The upstream checkout's
standalone lock and test-only `paste` advisory are tracked upstream.

[nuget]: https://learn.microsoft.com/en-us/nuget/api/package-base-address-resource
[pypi]: https://docs.pypi.org/api/json/
[cargo]: https://doc.rust-lang.org/cargo/reference/registry-index.html

[docfx]: https://github.com/dotnet/docfx/blob/v2.81.0/Directory.Packages.props
[nuget-index]: https://api.nuget.org/v3/index.json
[brew-registry]: https://formulae.brew.sh/formula/gcc
[llvm-apt]: https://apt.llvm.org/
[windows-image]: https://github.com/actions/runner-images/blob/win25-vs2026/20261123.321/images/windows/Windows2025-VS2026-Readme.md
[vs-release]: https://learn.microsoft.com/en-us/visualstudio/releases/2026/release-notes
