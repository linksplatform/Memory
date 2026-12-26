#pragma once

#include "CResizableDirectMemory.h"

namespace Platform::Memory
{
    template <typename TMemory>
    concept CFixedDirectMemory = CDirectMemory<TMemory> && !CResizableDirectMemory<TMemory> &&
        requires(const TMemory& memory)
    {
        { memory.Capacity() } -> std::convertible_to<std::size_t>;
    };
}
