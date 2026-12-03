#pragma once

#include <cstddef>
#include <cstdlib>
#include <cstring>
#include <format>
#include <new>
#include <string>

#include "ResizableDirectMemoryBase.h"

namespace Platform::Memory
{
    // Resizable direct memory stored in a heap block. TBase is the optional list of interfaces to
    // implement (issue #75): HeapResizableDirectMemory derives from no interface and is used through
    // the CResizableDirectMemory concept, and BasicHeapResizableDirectMemory<IResizableDirectMemory>
    // can also be used through an IResizableDirectMemory reference.
    template <typename... TBase>
    class BasicHeapResizableDirectMemory final
        : public ResizableDirectMemoryBase<BasicHeapResizableDirectMemory<TBase...>, TBase...>
    {
        using base = ResizableDirectMemoryBase<BasicHeapResizableDirectMemory<TBase...>, TBase...>;
        friend base;
        using typename base::capacity_t;

        public: using base::MinimumCapacity;
        public: using base::Pointer;
        public: using base::ReservedCapacity;
        public: using base::UsedCapacity;

        public: BasicHeapResizableDirectMemory(capacity_t minimumReservedCapacity = MinimumCapacity)
        {
            if (minimumReservedCapacity < MinimumCapacity)
            {
                minimumReservedCapacity = MinimumCapacity;
            }
            ReservedCapacity(minimumReservedCapacity);
            UsedCapacity(0);
        }

        // Deep copy: preserves the reservation and growth step and copies the used bytes.
        // The unused tail of the new block is zero-filled by OnReservedCapacityChanged.
        public: BasicHeapResizableDirectMemory(const BasicHeapResizableDirectMemory& other)
        {
            ReservedCapacity(other.ReservedCapacity());
            if (other.UsedCapacity() > 0)
            {
                std::memcpy(Pointer(), other.Pointer(), other.UsedCapacity());
            }
            UsedCapacity(other.UsedCapacity());
            this->GrowthStep(other.GrowthStep());
        }

        // Takes ownership of the block; the moved-from object is left empty (no block, zero
        // capacities) and can still be resized or destroyed.
        public: BasicHeapResizableDirectMemory(BasicHeapResizableDirectMemory&& other) noexcept
        {
            this->Swap(other);
        }

        // Copy-and-swap: copy assignment allocates before releasing the old block, so a failed
        // allocation leaves this object unchanged.
        public: BasicHeapResizableDirectMemory& operator=(BasicHeapResizableDirectMemory other) noexcept
        {
            this->Swap(other);
            return *this;
        }

        // Description for diagnostics, like ObjectName in the C# class.
        public: std::string ObjectName() const
        {
            return std::format("Heap stored memory block at {} address.", static_cast<const void*>(Pointer()));
        }

        private: void OnReservedCapacityChanged(capacity_t oldReservedCapacity, capacity_t newReservedCapacity)
        {
            if (newReservedCapacity == 0)
            {
                std::free(Pointer());
                Pointer() = nullptr;
                return;
            }

            auto* pointer = std::realloc(Pointer(), newReservedCapacity);
            if (pointer == nullptr)
            {
                throw std::bad_alloc{};
            }
            if (newReservedCapacity > oldReservedCapacity)
            {
                std::memset(static_cast<std::byte*>(pointer) + oldReservedCapacity, 0, newReservedCapacity - oldReservedCapacity);
            }
            Pointer() = pointer;
        }

        public: ~BasicHeapResizableDirectMemory()
        {
            std::free(Pointer());
        }
    };

    using HeapResizableDirectMemory = BasicHeapResizableDirectMemory<>;
}
