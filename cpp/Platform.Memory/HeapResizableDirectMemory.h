#pragma once

#include <algorithm>
#include <cstddef>
#include <cstdlib>
#include <cstring>
#include <execution>
#include <new>
#include <ranges>

#include "ResizableDirectMemoryBase.h"

namespace Platform::Memory
{
    namespace Internal
    {
        inline auto as_bytes(void* raw_pointer, std::size_t capacity)
        {
            auto pointer = static_cast<std::byte*>(raw_pointer);
            return std::ranges::subrange(pointer, pointer + capacity);
        }
    }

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
            auto mem = Internal::as_bytes(other.Pointer(), other.UsedCapacity());
            Pointer() = std::copy(
                std::execution::par_unseq,
                mem.begin(), mem.end(),
                static_cast<std::byte*>(Pointer())
            );
            ReservedCapacity(other.ReservedCapacity());
            UsedCapacity(other.UsedCapacity());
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
