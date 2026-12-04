<!-- markdownlint-disable-next-line MD043 -->
# Focused C++ translation regression check

The regular CMake/CTest targets run these tests in CI. This fallback compiles
only the translation cases with an existing C++23 compiler when the local
CMake version is older than the repository minimum. It runs one compiler at
a time and uses small allocations and finite waits.

Pass unpacked GoogleTest sources, Microsoft GSL and mio include directories,
and an output directory outside the checkout:

```sh
bash experiments/cpp-translation-parity/check.sh \
  /tmp/deps/googletest /tmp/deps/GSL/include /tmp/deps/mio/include \
  /tmp/parity-build > /tmp/parity-check.log 2>&1
```

This checks initialized and aliased growth, shared and asynchronous access,
alignment, closed storage, read-only mappings, rollback, durability callbacks,
cancellation and bulk file-array I/O under ASan/UBSan. The compatibility
setter checks deliberately exercise deprecated APIs, so their deprecation
diagnostics are suppressed for this focused build.
