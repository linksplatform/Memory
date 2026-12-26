#include <FunctionArrayMemory.h>
#include <cstddef>
#include <iostream>
#include <unordered_map>

int main()
{
    using namespace Platform::Memory;
    // Generate a checkerboard and store only pixels that have been painted.
    constexpr std::size_t width = 1024;
    std::unordered_map<std::size_t, int> paint;
    FunctionArrayMemory<int> pixels(width * width,
        [&](std::size_t i)
        {
            if (auto it = paint.find(i); it != paint.end())
                return it->second;
            return (i / width + i % width) % 2 == 0 ? 0 : 255;
        },
        [&](std::size_t i, int colour) { paint[i] = colour; });

    std::cout << pixels.Get(width) << '\n';
    pixels[width] = 128;
    std::cout << pixels.Get(width) << '\n';

    // Simulate a device that always reads zero and discards writes.
    FunctionArrayMemory<int> zero(16, [](std::size_t) { return 0; }, [](std::size_t, int) {});
    zero[0] = 42;
    std::cout << zero.Get(0) << '\n';
}
