#pragma once

#include <cstddef>
#include <cstdlib>
#include <cstring>
#include <format>
#include <new>
#include <string>
#include <type_traits>

#include "ResizableDirectMemoryBase.h"

namespace Platform::Memory
{
    // Controls initialization of the initial heap reservation and newly reserved bytes on growth.
    enum class HeapMemoryInitialization
    {
        Zero,
        // Bytes may contain stale or uninitialized data. Write them before reading or exposing them.
        Uninitialized
    };

    namespace Internal
    {
        // Only configurable heap types store an initialization setting.
        class HeapMemoryInitializationOption
        {
            protected: HeapMemoryInitialization _heapInitialization = HeapMemoryInitialization::Zero;
        };
    }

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

        using InitializationOption = Internal::HeapMemoryInitializationOption;
        static constexpr bool HasInitializationOption = (std::is_same_v<TBase, InitializationOption> || ...);

        public: using base::MinimumCapacity;
        public: using base::Pointer;
        public: using base::ReservedCapacity;
        public: using base::UsedCapacity;

        public: BasicHeapResizableDirectMemory(capacity_t minimumReservedCapacity = MinimumCapacity)
        {
            ReserveInitialCapacity(minimumReservedCapacity);
        }

        public: BasicHeapResizableDirectMemory(capacity_t minimumReservedCapacity, HeapMemoryInitialization initialization)
            requires HasInitializationOption
        {
            SetInitialization(initialization);
            ReserveInitialCapacity(minimumReservedCapacity);
        }

        // Deep copy: preserves the reservation, growth step, and initialization policy and copies
        // the used bytes.
        public: BasicHeapResizableDirectMemory(const BasicHeapResizableDirectMemory& other)
        {
            SetInitialization(other.Initialization());
            ReservedCapacity(other.ReservedCapacity());
            if (other.UsedCapacity() > 0)
            {
                std::memcpy(Pointer(), other.Pointer(), other.UsedCapacity());
            }
            UsedCapacity(other.UsedCapacity());
            this->GrowthStep(other.GrowthStep());
        }

        // Takes ownership of the block and its settings. The moved-from object is left empty
        // with the default growth step and its original initialization policy.
        public: BasicHeapResizableDirectMemory(BasicHeapResizableDirectMemory&& other) noexcept
        {
            SetInitialization(other.Initialization());
            this->Swap(other);
        }

        // Copy-and-swap: copy assignment allocates before releasing the old block, so a failed
        // allocation leaves this object unchanged.
        public: BasicHeapResizableDirectMemory& operator=(BasicHeapResizableDirectMemory other) noexcept
        {
            this->Swap(other);
            SetInitialization(other.Initialization());
            return *this;
        }

        // Description for diagnostics, like ObjectName in the C# class.
        public: std::string ObjectName() const
        {
            return std::format("Heap stored memory block at {} address.", static_cast<const void*>(Pointer()));
        }

        private: void ReserveInitialCapacity(capacity_t minimumReservedCapacity)
        {
            if (minimumReservedCapacity < MinimumCapacity)
            {
                minimumReservedCapacity = MinimumCapacity;
            }
            ReservedCapacity(minimumReservedCapacity);
        }

        private: HeapMemoryInitialization Initialization() const noexcept
        {
            if constexpr (HasInitializationOption)
            {
                return this->_heapInitialization;
            }
            return HeapMemoryInitialization::Zero;
        }

        private: void SetInitialization(HeapMemoryInitialization initialization) noexcept
        {
            if constexpr (HasInitializationOption)
            {
                this->_heapInitialization = initialization;
            }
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
            if (newReservedCapacity > oldReservedCapacity && Initialization() != HeapMemoryInitialization::Uninitialized)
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

    template <typename... TBase>
    using ConfigurableHeapResizableDirectMemory =
        BasicHeapResizableDirectMemory<Internal::HeapMemoryInitializationOption, TBase...>;
}
