// Checks that the pointer callback runs when a failed reservation moves the block.
// Build: g++ -std=c++20 -I cpp/Platform.Memory experiments/cpp-failed-resize-notification/main.cpp
#include <cstddef>
#include <cstdio>
#include <stdexcept>
#include <ResizableDirectMemoryNotifications.h>

using namespace Platform::Memory;

struct Block : ResizableDirectMemoryNotifications
{
    void* Pointer = nullptr;
    std::size_t Capacity = 0;
    void* FailedResizePointer = nullptr;

    void Reserve(std::size_t value)
    {
        ResizeAndNotify(Pointer, Capacity, value, [this, value]
        {
            if (FailedResizePointer)
            {
                Pointer = FailedResizePointer;
                throw std::runtime_error("Simulated resize failure.");
            }
            Capacity = value;
        });
    }
};

int main()
{
    std::byte restored{};
    Block block;
    int pointerCalls = 0;
    int capacityCalls = 0;
    block.SetPointerChangedCallback([&](void* oldPointer, void* newPointer)
    {
        pointerCalls += oldPointer == nullptr && newPointer == &restored;
    });
    block.SetCapacityChangedCallback([&](std::size_t, std::size_t) { ++capacityCalls; });
    block.FailedResizePointer = &restored;
    bool threw = false;
    try
    {
        block.Reserve(8);
    }
    catch (const std::runtime_error&)
    {
        threw = true;
    }
    std::printf("threw=%d pointerCalls=%d capacityCalls=%d\n", threw, pointerCalls, capacityCalls);
    return threw && pointerCalls == 1 && capacityCalls == 0 ? 0 : 1;
}
