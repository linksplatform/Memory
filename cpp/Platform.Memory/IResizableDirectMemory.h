#pragma once

#include <cstddef>
#include <limits>
#include <stdexcept>

#include "IDirectMemory.h"
#include "ResizableDirectMemoryNotifications.h"

namespace Platform::Memory
{
    namespace Internal
    {
        template <typename TMemory>
        void Reserve(TMemory& memory, std::size_t additional)
        {
            const auto used = memory.UsedCapacity();
            if (additional > (std::numeric_limits<std::size_t>::max)() - used)
            {
                throw std::length_error("Required capacity exceeds the maximum reserved capacity.");
            }
            const auto required = used + additional;
            if (required > memory.ReservedCapacity())
            {
                memory.ReservedCapacity(required);
            }
        }
    }

    class IResizableDirectMemory : public IDirectMemory, public ResizableDirectMemoryNotifications
    {
    protected:
        using capacity_t = std::size_t;
    public:
        virtual capacity_t ReservedCapacity() const = 0;
        virtual void ReservedCapacity(capacity_t) = 0;


        virtual capacity_t UsedCapacity() const = 0;
        virtual void UsedCapacity(capacity_t) = 0;

        // Makes room for additional bytes beyond UsedCapacity(), following the
        // implementation's growth policy. UsedCapacity() stays the same.
        void Reserve(capacity_t additional)
        {
            Internal::Reserve(*this, additional);
        }
    };
}
