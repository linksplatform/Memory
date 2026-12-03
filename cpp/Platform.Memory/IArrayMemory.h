#pragma once

#include <cstddef>

#include "IMemory.h"

namespace Platform::Memory
{
    template <typename ...> class IArrayMemory;

    // Mirrors the C# IArrayMemory<TElement>: Size() is inherited from IMemory and reports bytes,
    // Length() reports the number of complete elements, and Get/Set implement the C# indexer.
    // Get throws std::out_of_range when index >= Length(), like the C# indexer throws
    // ArgumentOutOfRangeException. Each implementation also provides operator[] with the access
    // type that suits its storage (a reference for in-memory storage, a proxy for files).
    template <typename TElement> class IArrayMemory<TElement> : public IMemory
    {
    public:
        virtual std::size_t Length() = 0;

        virtual TElement Get(std::size_t index) = 0;

        virtual void Set(std::size_t index, TElement value) = 0;

        std::size_t length() { return Length(); }
    };
}
