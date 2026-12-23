// Reproducer for https://github.com/linksplatform/Memory/issues/121:
// copying a HeapResizableDirectMemory with used bytes wrote through a null
// pointer, and copy assignment shared the block and freed it twice.
#include <HeapResizableDirectMemory.h>

#include <cstdio>
#include <utility>

using Platform::Memory::HeapResizableDirectMemory;

static int failures = 0;
#define CHECK(condition) do { if (!(condition)) { std::printf("FAIL %s:%d %s\n", __FILE__, __LINE__, #condition); ++failures; } } while (false)

int main(int argc, char**)
{
    HeapResizableDirectMemory source{4096};
    source.UsedCapacity(3);
    static_cast<std::byte*>(source.Pointer())[2] = std::byte{0x2a};
    if (argc > 1)
    {
        // Copy assignment only: shows the double free without the copy-constructor crash.
        HeapResizableDirectMemory target{4096};
        target = source;
        CHECK(target.Pointer() != source.Pointer());
    }
    else
    {
        HeapResizableDirectMemory copy{source};
        CHECK(copy.Pointer() != nullptr && copy.Pointer() != source.Pointer());
        CHECK(copy.UsedCapacity() == 3 && static_cast<std::byte*>(copy.Pointer())[2] == std::byte{0x2a});
        HeapResizableDirectMemory moved{std::move(copy)};
        CHECK(copy.Pointer() == nullptr && static_cast<std::byte*>(moved.Pointer())[2] == std::byte{0x2a});
    }
    std::printf(failures == 0 ? "PASS\n" : "FAILURES %d\n", failures);
    return failures == 0 ? 0 : 1;
}
