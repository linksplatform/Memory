#include <Platform.Memory.h>
#include <iostream>
#include <span>
#include <thread>
#include <vector>

int main()
{
    using namespace Platform::Memory;
    ConfigurableHeapResizableDirectMemory<> storage(4096, HeapMemoryInitialization::Uninitialized, 64);
    auto values = AsRawMemory<int>(storage);
    SharedMemory<int, decltype(values)> shared(values);
    shared.GrowZeroed(1);
    std::vector<std::thread> writers;
    for (int i = 0; i < 4; ++i)
        writers.emplace_back([&] { for (int j = 0; j < 100; ++j) shared.Write([](std::span<int> v) { ++v[0]; }); });
    for (auto& writer : writers) writer.join();
    const int total = shared.Read([](std::span<const int> v) { return v[0]; });
    std::cout << "Count: " << total << '\n';
    return total == 400 ? 0 : 1;
}
