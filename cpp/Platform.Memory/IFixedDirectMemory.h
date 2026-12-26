#pragma once

#include "IMemory.h"

namespace Platform::Memory
{
    // Fixed storage exposes its address by value so callers cannot replace it through the interface.
    class IFixedDirectMemory : public IMemory
    {
    public:
        virtual std::size_t Capacity() const = 0;
        virtual void* Pointer() = 0;
        virtual const void* Pointer() const = 0;
    };
}
