#pragma once

#include <cstddef>
#include <cstdlib>
#include <cstring>
#include <new>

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

        HeapResizableDirectMemory(const HeapResizableDirectMemory& other)
        {
            ReservedCapacity(other.ReservedCapacity());
            if (other.UsedCapacity() != 0)
            {
                std::memcpy(Pointer(), other.Pointer(), other.UsedCapacity());
            }
            UsedCapacity(other.UsedCapacity());
        }

        HeapResizableDirectMemory(HeapResizableDirectMemory&& other) noexcept : ResizableDirectMemoryBase(other)
        {
            other.Pointer() = nullptr;
            other.UsedCapacity(0);
            other.ReservedCapacity(0);
        }

        HeapResizableDirectMemory& operator=(HeapResizableDirectMemory other) noexcept
        {
            std::free(Pointer());
            ResizableDirectMemoryBase::operator=(other);
            other.Pointer() = nullptr;
            return *this;
        }

        protected: void OnReservedCapacityChanged(capacity_t oldReservedCapacity, capacity_t newReservedCapacity) final
        {
            if (newReservedCapacity == 0)
            {
                std::free(Pointer());
                Pointer() = nullptr;
                return;
            }

            auto pointer = static_cast<std::byte*>(std::realloc(Pointer(), newReservedCapacity));
            if (pointer == nullptr)
            {
                throw std::bad_alloc();
            }
            if (newReservedCapacity > oldReservedCapacity)
            {
                std::memset(pointer + oldReservedCapacity, 0, newReservedCapacity - oldReservedCapacity);
            }
            Pointer() = pointer;
        }

        public: ~HeapResizableDirectMemory() final
        {
            std::free(Pointer());
        }
    };
}
