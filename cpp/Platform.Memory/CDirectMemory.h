#pragma once

#include <concepts>

#include "CMemory.h"

namespace Platform::Memory
{
    // Static-polymorphism counterpart of IDirectMemory: a CMemory whose bytes start at Pointer().
    template <typename TSelf>
    concept CDirectMemory = CMemory<TSelf> && requires(TSelf& memory, const TSelf& constMemory)
    {
        { memory.Pointer() } -> std::convertible_to<void*>;
        { constMemory.Pointer() } -> std::convertible_to<const void*>;
    };
}
