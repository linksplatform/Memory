#pragma once

#include <concepts>
#include <cstddef>

#include "CMemory.h"

namespace Platform::Memory
{
    // Static-polymorphism counterpart of IArrayMemory<TElement>: a CMemory with a const Length()
    // in elements, Get/Set, and an operator[] that reads on const objects and can be assigned
    // TElement values on mutable ones.
    template <typename TSelf, typename TElement>
    concept CArrayMemory = CMemory<TSelf> &&
        requires(TSelf& memory, const TSelf& constMemory, std::size_t index, const TElement& value)
    {
        { constMemory.Length() } -> std::convertible_to<std::size_t>;
        { constMemory.Get(index) } -> std::convertible_to<TElement>;
        memory.Set(index, value);
        { constMemory[index] } -> std::convertible_to<TElement>;
        memory[index] = value;
    };
}
