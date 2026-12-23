// Checks that HeapResizableDirectMemory survives self-move and self-copy
// assignment (#121 follow-up): the block, capacities and bytes must be kept,
// and ASan must report no double free or leak.
// Build: g++ -std=c++23 -fsanitize=address,undefined -I cpp/Platform.Memory \
//          experiments/heap-self-assign-asan/check.cpp -o /tmp/self-assign && /tmp/self-assign
#include <HeapResizableDirectMemory.h>

#include <cstdio>
#include <utility>

using Platform::Memory::HeapResizableDirectMemory;

static int failures = 0;
#define CHECK(condition) do { if (!(condition)) { std::printf("FAIL %s:%d %s\n", __FILE__, __LINE__, #condition); ++failures; } } while (false)

int main()
{
    HeapResizableDirectMemory memory{4096};
    memory.UsedCapacity(2);
    auto* block = memory.Pointer();
    const auto reserved = memory.ReservedCapacity();
    static_cast<std::byte*>(block)[1] = std::byte{0x44};

    auto& self = memory;
    memory = std::move(self);
    CHECK(memory.Pointer() == block);
    CHECK(memory.ReservedCapacity() == reserved && memory.UsedCapacity() == 2);
    CHECK(static_cast<std::byte*>(memory.Pointer())[1] == std::byte{0x44});

    memory = self;
    CHECK(memory.ReservedCapacity() == reserved && memory.UsedCapacity() == 2);
    CHECK(static_cast<std::byte*>(memory.Pointer())[1] == std::byte{0x44});

    std::printf(failures == 0 ? "PASS\n" : "FAILURES %d\n", failures);
    return failures == 0 ? 0 : 1;
}
