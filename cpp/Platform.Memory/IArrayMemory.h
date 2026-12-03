#pragma once

#include "IMemory.h"

namespace Platform::Memory
{
    template <typename ...> class IArrayMemory;
    template <typename TElement> class IArrayMemory<TElement> : public IMemory
    {
    public:
    };
}
