#include "HeapResizableDirectMemory.h"

#include <algorithm>
#include <array>
#include <chrono>
#include <cstring>
#include <format>
#include <iostream>
#include <optional>
#include <string>

namespace
{
    using Platform::Memory::HeapMemoryInitialization;
    using Platform::Memory::HeapResizableDirectMemory;
    using Clock = std::chrono::steady_clock;

    // Keep an optimizing compiler from eliminating the overwrite as a dead store.
    void* (*volatile Fill)(void*, int, std::size_t) = std::memset;

    double Measure(std::size_t byteCount, bool grow, bool overwrite, HeapMemoryInitialization initialization)
    {
        std::optional<HeapResizableDirectMemory> memory;
        const auto oldCapacity = grow ? HeapResizableDirectMemory::MinimumCapacity : 0;
        if (grow)
        {
            memory.emplace(oldCapacity, initialization);
            Fill(memory->Pointer(), 0x5a, oldCapacity);
            memory->UsedCapacity(oldCapacity);
        }

        const auto start = Clock::now();
        if (grow)
        {
            memory->ReservedCapacity(oldCapacity + byteCount);
        }
        else
        {
            memory.emplace(byteCount, initialization);
        }
        if (overwrite)
        {
            Fill(static_cast<std::byte*>(memory->Pointer()) + oldCapacity, 0x42, byteCount);
        }
        return std::chrono::duration<double, std::micro>(Clock::now() - start).count();
    }
}

int main()
{
    constexpr int samples = 31;
    std::cout << "New bytes   Scenario                     Zero (us)    Skip (us)   Speedup\n";
    for (const auto byteCount : {64 * 1024, 16 * 1024 * 1024})
    {
        for (const auto grow : {false, true})
        {
            for (const auto overwrite : {false, true})
            {
                std::array<double, samples> zero;
                std::array<double, samples> skip;
                // Warm up both paths and alternate the order of the measured runs.
                for (int sample = -4; sample < samples; ++sample)
                {
                    const auto zeroFirst = sample % 2 == 0;
                    const auto first = Measure(byteCount, grow, overwrite,
                        zeroFirst ? HeapMemoryInitialization::Zero : HeapMemoryInitialization::Uninitialized);
                    const auto second = Measure(byteCount, grow, overwrite,
                        zeroFirst ? HeapMemoryInitialization::Uninitialized : HeapMemoryInitialization::Zero);
                    if (sample >= 0)
                    {
                        zero[sample] = zeroFirst ? first : second;
                        skip[sample] = zeroFirst ? second : first;
                    }
                }
                std::sort(zero.begin(), zero.end());
                std::sort(skip.begin(), skip.end());
                const auto scenario = std::string(grow ? "grow" : "allocate") + (overwrite ? " + overwrite" : "");
                const auto zeroMedian = zero[samples / 2];
                const auto skipMedian = skip[samples / 2];
                std::cout << std::format("{:9}   {:24} {:12.3f} {:12.3f} {:8.2f}x\n",
                    byteCount, scenario, zeroMedian, skipMedian, zeroMedian / skipMedian);
            }
        }
    }
}
