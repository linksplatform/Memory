<!-- markdownlint-disable-next-line MD043 -->
# Typed and shared C++ memory

This example reserves a 64-byte-aligned heap block, initializes one integer,
and increments it from four threads through scoped write callbacks. The final
read returns 400. The heap owner outlives both wrappers.

With the repository's Conan dependencies installed, configure with
`LINKS_PLATFORM_TESTS=ON`, build `TypedMemoryExample`, and run it from the
build's `bin` directory. CTest also runs this example.

See the [C++ API guide](../../cpp/README.md) for initialized growth,
read-only mappings, durability controls and callback lifetime rules.
