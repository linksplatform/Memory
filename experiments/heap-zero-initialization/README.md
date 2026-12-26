<!-- markdownlint-disable-next-line MD043 -->
# Heap zero-initialization benchmark

The benchmark compares the default clearing behavior with the opt-out in C#
and C++. It times initial reservation and growth from a filled system page,
with and without an immediate overwrite of all new bytes. The two sizes are
64 KiB and 16 MiB. Each row reports the median of 31 measurements per mode
after four warm-up measurements. The modes alternate order, and timing
excludes setup and disposal. The C++ benchmark uses
`ConfigurableHeapResizableDirectMemory<>` for both modes.

Run from the repository root with the pinned .NET SDK and a C++23 compiler.

```sh
benchmark_dir=experiments/heap-zero-initialization
DOTNET_TieredCompilation=0 dotnet run \
  --project "$benchmark_dir/HeapZeroInitialization.csproj" -c Release

c++ -std=c++23 -O2 -I cpp/Platform.Memory \
  "$benchmark_dir/benchmark.cpp" -o /tmp/heap-zero-initialization
/tmp/heap-zero-initialization
```

Reservation-only timings can reflect deferred page faults when the allocator
returns untouched pages. The overwrite rows include the work of initializing
the new bytes before use. Results depend on the allocator, runtime, operating
system, and memory bandwidth.
