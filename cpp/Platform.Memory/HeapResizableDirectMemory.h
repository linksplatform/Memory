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
    class HeapResizableDirectMemory final : public ResizableDirectMemoryBase
    {
        using ResizableDirectMemoryBase::capacity_t;
        public: HeapResizableDirectMemory(capacity_t minimumReservedCapacity = MinimumCapacity)
        {
            if (minimumReservedCapacity < MinimumCapacity)
            {
                minimumReservedCapacity = MinimumCapacity;
            }
            ReservedCapacity(minimumReservedCapacity);
            UsedCapacity(0);
        }

        // Deep copy: allocates a block with the same reserved capacity and copies the used bytes.
        // The unused tail of the new block is zero-filled by OnReservedCapacityChanged.
        public: HeapResizableDirectMemory(const HeapResizableDirectMemory& other)
        {
            ReservedCapacity(other.ReservedCapacity());
            if (other.UsedCapacity() > 0)
            {
                std::memcpy(Pointer(), other.Pointer(), other.UsedCapacity());
            }
            UsedCapacity(other.UsedCapacity());
        }

        // Takes ownership of the block; the moved-from object is left empty (no block, zero
        // capacities) and can still be resized or destroyed.
        public: HeapResizableDirectMemory(HeapResizableDirectMemory&& other) noexcept
        {
            Swap(other);
        }

        // Copy-and-swap: copy assignment allocates before releasing the old block, so a failed
        // allocation leaves this object unchanged.
        public: HeapResizableDirectMemory& operator=(HeapResizableDirectMemory other) noexcept
        {
            Swap(other);
            return *this;
        }

        // Description for diagnostics, like ObjectName in the C# class.
        public: std::string ObjectName() const
        {
            return std::format("Heap stored memory block at {} address.", static_cast<const void*>(Pointer()));
        }

        protected: void OnReservedCapacityChanged(capacity_t oldReservedCapacity, capacity_t newReservedCapacity) final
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

        public: ~HeapResizableDirectMemory() final
        {
            std::free(Pointer());
        }
    };
}
