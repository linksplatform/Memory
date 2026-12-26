#pragma once

#include <cstddef>
#include <limits>
#include <stdexcept>

#include "IDirectMemory.h"
#include "CapacityErrors.h"
#include "ResizableDirectMemoryNotifications.h"

namespace Platform::Memory
{
    namespace Internal
    {
        inline std::size_t RequiredCapacity(std::size_t used, std::size_t additional)
        {
            if (additional > (std::numeric_limits<std::size_t>::max)() - used)
            {
                throw CapacityOverflowException("Required capacity exceeds the maximum reserved capacity.");
            }
            return used + additional;
        }
    }

    class IResizableDirectMemory : public IDirectMemory, public ResizableDirectMemoryNotifications
    {
    protected:
        using capacity_t = std::size_t;
    public:
        virtual bool IsReadOnly() const { return false; }
        // Optional backend operations let an asynchronous owner flush and close through this
        // interface. Heap backends need only their normal destructor.
        virtual void Flush() {}
        virtual void Sync() { Flush(); }
        virtual bool IsFileMapping() const { return false; }
        virtual void Close() {}
        virtual capacity_t ReservedCapacity() const = 0;
        [[deprecated("Use Reserve(additional) or ShrinkToFit().")]]
        virtual void ReservedCapacity(capacity_t) = 0;

        virtual capacity_t UsedCapacity() const = 0;
        [[deprecated("Use Resize(size).")]]
        virtual void UsedCapacity(capacity_t) = 0;

        // The default implementations also support types that implement the original interface.
#if defined(_MSC_VER)
#pragma warning(push)
#pragma warning(disable : 4996)
#elif defined(__GNUC__)
#pragma GCC diagnostic push
#pragma GCC diagnostic ignored "-Wdeprecated-declarations"
#endif
        virtual void SetCapacity(capacity_t value) { ReservedCapacity(value); }

        // Makes room for additional bytes beyond UsedCapacity(), following the
        // implementation's growth policy. UsedCapacity() stays the same.
        void Reserve(capacity_t additional)
        {
            const auto required = Internal::RequiredCapacity(UsedCapacity(), additional);
            if (required > ReservedCapacity())
            {
                ReservedCapacity(required);
            }
        }

        // Sets the used byte count, growing the reservation when needed. Initialize
        // newly used bytes before reading or exposing them.
        virtual void Resize(capacity_t size)
        {
            if (size > ReservedCapacity())
            {
                ReservedCapacity(size);
            }
            UsedCapacity(size);
        }

        bool TryGrow(capacity_t additional)
        {
            if (additional > ReservedCapacity() - UsedCapacity() || (IsReadOnly() && additional != 0))
            {
                return false;
            }
            UsedCapacity(UsedCapacity() + additional);
            return true;
        }

        // Releases any spare reservation.
        void ShrinkToFit()
        {
            const auto size = UsedCapacity();
            if (size < ReservedCapacity())
            {
                ReservedCapacity(size);
            }
        }
#if defined(_MSC_VER)
#pragma warning(pop)
#elif defined(__GNUC__)
#pragma GCC diagnostic pop
#endif
    };
}
