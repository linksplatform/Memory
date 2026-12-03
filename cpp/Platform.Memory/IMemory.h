#pragma once

#include <cstddef>

namespace Platform::Memory
{
    class IMemory
    {
    public:
        virtual std::size_t Size() const = 0;

        std::size_t size() const { return Size(); }

        virtual ~IMemory() = default;
    };
}
