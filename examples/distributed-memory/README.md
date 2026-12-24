<!-- markdownlint-disable-next-line MD043 -->
# Distributed memory over two file shares

Mount two writable shares from separate file servers and give each mount a
directory for the test. The shares must support writable memory mapping and
resizing. The same check works with two local drives.

Export the directory paths and run the C# test from the repository root.

```sh
export PLATFORM_MEMORY_SEGMENT_ROOT_A=/mnt/first/memory-test
export PLATFORM_MEMORY_SEGMENT_ROOT_B=/mnt/second/memory-test
dotnet test --project csharp/Platform.Memory.Tests --framework net11.0 -- \
  --filter-method '*PlacesFilesRoundRobin*'
```

For C++, build `Platform.Memory.Tests` with `LINKS_PLATFORM_TESTS=ON`, then run
the placement test from the build directory with the same environment.

```sh
bin/Platform.Memory.Tests \
  --gtest_filter='DistributedDirectMemory.PlacesFilesRoundRobin*'
```

Each test writes across three segments, checks that the first share holds the
first and third files, and reopens the array after shrinking and closing it.
The tests create and clean up their own subdirectories under the two roots.
