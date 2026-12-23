<!-- markdownlint-disable-next-line MD043 -->
# Building the documentation

The [documentation workflow](../.github/workflows/documentation.yml) builds the
site on pull requests and publishes it from `main`. Both package workflows
also call it with the saved release commit after publishing a GitHub release,
including when a manual dispatch resumes a release. This avoids relying on
events from the Actions token. The workflow can be run manually on `main`
to rebuild Pages independently of package publication.

For a local check, install the SDK in `global.json`, Rust via rustup, Python 3,
Doxygen 1.9.8 and Typst 0.15.1. Start at the repository root with a clean
`csharp/obj` directory and no previous `target/doc` output.

```bash
git submodule update --init rust
cd csharp
dotnet restore --locked-mode
dotnet restore Docs --locked-mode
dotnet build Platform.Memory -c Release --no-restore -p:ContinuousIntegrationBuild=true
dotnet run --project Docs -c Release --no-restore -- Platform.Memory/bin/Release/*/Platform.Memory.xml
bash ../examples/csharp-api-docs/check.sh obj/docfx/site
mkdir -p obj/pages
cp ../docs/index.html obj/pages/
cp obj/docfx/site/README.html obj/docfx/site/index.html
mv obj/docfx/site obj/pages/csharp
git ls-files 'Platform.Memory/*.cs' > obj/pdf-sources.txt
typst compile source.typst obj/pages/csharp/Platform.Memory.pdf
cd ..
doxygen docs/Doxyfile
RUSTDOCFLAGS='-D warnings' cargo doc --locked --all-features --no-deps -p platform-mem
mv target/doc csharp/obj/pages/rust
python3 examples/csharp-api-docs/check-links.py csharp/obj/pages
python3 -m http.server --bind 127.0.0.1 --directory csharp/obj/pages
```

Open <http://127.0.0.1:8000/>. Check new C# APIs with compiler XML comments
or `<inheritdoc/>`. The build compares public and protected documentation IDs
from both targets with the rendered headings and checks each summary.
For each new C++ header, add an `@file` description in [headers.dox](headers.dox).
The Rust reference follows the submodule revision with all crate features enabled.
