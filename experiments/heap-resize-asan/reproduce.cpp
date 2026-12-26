// Reproducer from https://github.com/linksplatform/Memory/issues/93:
// shrink a 4 KiB heap reservation to 1 KiB with 0 and 1024 used bytes, then
// check growth, equal capacity, invalid shrink and allocation failure.
// Run with ASAN_OPTIONS=allocator_may_return_null=1:max_allocation_size_mb=64.
#include <HeapResizableDirectMemory.h>

#include <algorithm>
#include <cstdio>
#include <new>
#include <stdexcept>

using Platform::Memory::HeapResizableDirectMemory;

static int failures = 0;
#define CHECK(condition) do { if (!(condition)) { std::printf("FAIL %s:%d %s\n", __FILE__, __LINE__, #condition); ++failures; } } while (false)

static bool FilledWith(const void* p, std::size_t n, std::byte v)
{
    auto* b = static_cast<const std::byte*>(p);
    return std::all_of(b, b + n, [v](std::byte x) { return x == v; });
}

int main()
{
    for (std::size_t used : {0u, 1024u})
    {
        HeapResizableDirectMemory memory{4096};
        memory.UsedCapacity(used);
        std::fill_n(static_cast<std::byte*>(memory.Pointer()), 1024, std::byte{0x5a});
        memory.ReservedCapacity(1024);
        CHECK(memory.ReservedCapacity() == 1024 && memory.UsedCapacity() == used);
        CHECK(FilledWith(memory.Pointer(), 1024, std::byte{0x5a}));
    }
    {
        HeapResizableDirectMemory memory{4096};
        auto capacity = memory.ReservedCapacity();
        std::fill_n(static_cast<std::byte*>(memory.Pointer()), capacity, std::byte{0x5a});
        memory.ReservedCapacity(capacity * 2);
        auto* p = static_cast<std::byte*>(memory.Pointer());
        CHECK(FilledWith(p, capacity, std::byte{0x5a}) && FilledWith(p + capacity, capacity, std::byte{0}));
        auto* before = memory.Pointer();
        memory.ReservedCapacity(capacity * 2);
        CHECK(before == memory.Pointer());
    }
    {
        HeapResizableDirectMemory memory{4096};
        memory.UsedCapacity(1025);
        bool threw = false;
        try { memory.ReservedCapacity(1024); } catch (const std::invalid_argument&) { threw = true; }
        CHECK(threw && memory.ReservedCapacity() == 4096);
    }
    {
        HeapResizableDirectMemory memory{4096};
        auto* p = memory.Pointer();
        *static_cast<std::byte*>(p) = std::byte{0x5a};
        bool threw = false;
        try { memory.ReservedCapacity(128u * 1024 * 1024); } catch (const std::bad_alloc&) { threw = true; }
        CHECK(threw && memory.Pointer() == p && memory.ReservedCapacity() == 4096);
        CHECK(*static_cast<std::byte*>(p) == std::byte{0x5a});
    }
    std::printf("%s\n", failures == 0 ? "PASS" : "FAILED");
    return failures == 0 ? 0 : 1;
}
