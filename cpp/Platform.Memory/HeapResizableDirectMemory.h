#include <cstddef>
#include <cstdlib>
#include <cstring>
#include <new>
#include <utility>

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
            const auto usedCapacity = other.UsedCapacity();
            if (usedCapacity != 0)
            {
                std::memcpy(Pointer(), other.Pointer(), usedCapacity);
            }
            UsedCapacity(usedCapacity);
        }

        HeapResizableDirectMemory& operator=(const HeapResizableDirectMemory& other)
        {
            if (this != &other)
            {
                HeapResizableDirectMemory copy(other);
                SwapState(copy);
            }
            return *this;
        }

        HeapResizableDirectMemory(HeapResizableDirectMemory&& other) noexcept
        {
            SwapState(other);
        }

        HeapResizableDirectMemory& operator=(HeapResizableDirectMemory&& other) noexcept
        {
            HeapResizableDirectMemory moved(std::move(other));
            SwapState(moved);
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
                throw std::bad_alloc{};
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
