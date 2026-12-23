#pragma once

#include <concepts>
#include <cstddef>

#include "CDirectMemory.h"

namespace Platform::Memory
{
    // Static-polymorphism counterpart of IResizableDirectMemory: a CDirectMemory with reserved and
    // used capacities that can be read and changed.
    template <typename TSelf>
    concept CResizableDirectMemory = CDirectMemory<TSelf> &&
        requires(TSelf& memory, const TSelf& constMemory, std::size_t capacity)
    {
        { constMemory.ReservedCapacity() } -> std::convertible_to<std::size_t>;
        memory.ReservedCapacity(capacity);
        { constMemory.UsedCapacity() } -> std::convertible_to<std::size_t>;
        memory.UsedCapacity(capacity);
    };
}
