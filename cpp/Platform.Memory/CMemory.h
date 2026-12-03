#pragma once

#include <concepts>
#include <cstddef>

namespace Platform::Memory
{
    // Static-polymorphism counterpart of IMemory: any type with a const Size() in bytes. Generic
    // code can take `CMemory auto&` (or a constrained template parameter) and call members
    // without virtual dispatch, and a type does not have to derive from IMemory to satisfy it.
    template <typename TSelf>
    concept CMemory = requires(const TSelf& memory)
    {
        { memory.Size() } -> std::convertible_to<std::size_t>;
    };
}
