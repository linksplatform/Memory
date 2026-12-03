<!-- markdownlint-disable-next-line MD043 -->
# Cross-language mapped-file fixtures

Each implementation writes native-endian `u64` fixtures, and each reader opens
a fresh copy from every writer. The cases cover empty files, short files,
files exactly one page long, and files crossing a page boundary. The nonempty
cases end in a real zero value. The check verifies the closed file size, the
reported logical size, every value, and that reopening preserves all bytes.
The Rust fixture remaps each file to exactly its logical byte length before
closing it. The upstream Rust close operation preserves the current reservation.
The C# and C++ fixtures also check byte lengths around page boundaries,
including an aligned two-page file that previously reserved an extra page.
They verify explicit minimum reservations and check that overflow leaves the
file intact. To run just the C++ reservation cases, use
`MappedFileFixture check-reservation DIRECTORY` with an empty directory.

The C++ fixture checks growth, shrinkage, zero capacity and byte-sized reopen.
It also forces a replacement mapping failure on Linux and a truncation failure
on Windows and checks that the original bytes remain accessible.

Initialize the Rust submodule and build the three fixture executables from the
repository root. The C++ build uses the dependencies from `cpp/conanfile.txt`.
For Conan setup, see the
[workflow](../../.github/workflows/mapped-file-interop.yml).

```sh
git submodule update --init rust
dotnet restore examples/mapped-file-interop/Fixture.csproj --locked-mode
dotnet build examples/mapped-file-interop/Fixture.csproj -c Release --no-restore
bash cpp/install-local-conan-dependencies.sh --output-folder build/cpp
cmake -S cpp -B build/cpp \
  -DCMAKE_TOOLCHAIN_FILE=conan_toolchain.cmake \
  -DCMAKE_BUILD_TYPE=Release -DLINKS_PLATFORM_TESTS=ON
cmake --build build/cpp --target MappedFileFixture
cargo build --locked --manifest-path examples/mapped-file-interop/rust-fixture/Cargo.toml
bash examples/mapped-file-interop/check.sh \
  "$PWD/examples/mapped-file-interop/bin/Release/net11.0/Fixture" \
  "$PWD/build/cpp/bin/MappedFileFixture" \
  "$PWD/target/debug/mapped_file_fixture"
```
