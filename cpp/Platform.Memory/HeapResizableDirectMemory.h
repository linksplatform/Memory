#pragma once

#include <cstddef>
#include <algorithm>
#include <bit>
#include <cstdlib>
#include <cstring>
#include <format>
#include <memory_resource>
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
            protected: std::size_t _heapAlignment = 0;
            protected: std::pmr::memory_resource* _resource = nullptr;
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
            : BasicHeapResizableDirectMemory(minimumReservedCapacity, initialization, 0) {}

        public: BasicHeapResizableDirectMemory(capacity_t minimumReservedCapacity, HeapMemoryInitialization initialization,
            std::size_t alignment, std::pmr::memory_resource* resource = nullptr) requires HasInitializationOption
        {
            if (alignment != 0 && !std::has_single_bit(alignment))
            {
                throw std::invalid_argument("Alignment must be zero or a power of two.");
            }
            this->_heapAlignment = alignment;
            this->_resource = resource;
            SetInitialization(initialization);
            ReserveInitialCapacity(minimumReservedCapacity);
        }

        // Deep copy: preserves the reservation, growth step, and initialization policy and copies
        // the used bytes.
        public: BasicHeapResizableDirectMemory(const BasicHeapResizableDirectMemory& other)
        {
            SetInitialization(other.Initialization());
            if constexpr (HasInitializationOption)
            {
                this->_heapAlignment = other.Alignment();
                this->_resource = other._resource;
            }
            this->Reserve(other.ReservedCapacity());
            if (other.UsedCapacity() > 0)
            {
                std::memcpy(Pointer(), other.Pointer(), other.UsedCapacity());
            }
            this->Resize(other.UsedCapacity());
            this->GrowthStep(other.GrowthStep());
        }

        // Takes ownership of the block and its settings. The moved-from object is left empty
        // with the default growth step and its original initialization policy.
        public: BasicHeapResizableDirectMemory(BasicHeapResizableDirectMemory&& other) noexcept
        {
            SetInitialization(other.Initialization());
            if constexpr (HasInitializationOption)
            {
                this->_heapAlignment = other.Alignment();
                this->_resource = other._resource;
            }
            this->Swap(other);
        }

        // Copy-and-swap: copy assignment allocates before releasing the old block, so a failed
        // allocation leaves this object unchanged.
        public: BasicHeapResizableDirectMemory& operator=(BasicHeapResizableDirectMemory other) noexcept
        {
            this->Swap(other);
            SetInitialization(other.Initialization());
            if constexpr (HasInitializationOption)
            {
                std::swap(this->_heapAlignment, other._heapAlignment);
                std::swap(this->_resource, other._resource);
            }
            return *this;
        }

        public: std::size_t Alignment() const noexcept
        {
            if constexpr (HasInitializationOption) return this->_heapAlignment;
            return 0;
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
            this->Reserve(minimumReservedCapacity);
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
                Free(Pointer());
                Pointer() = nullptr;
                return;
            }

            if (newReservedCapacity > static_cast<capacity_t>((std::numeric_limits<std::ptrdiff_t>::max)()))
            {
                throw CapacityOverflowException("Heap reservation exceeds the addressable size.");
            }
            if constexpr (HasInitializationOption)
            {
                if (this->_resource)
                {
                    void* block;
                    try { block = this->_resource->allocate(newReservedCapacity, ResourceAlignment()); }
                    catch (const std::bad_alloc&)
                    {
                        throw AllocationException("Could not allocate heap memory.", std::current_exception());
                    }
                    if (Pointer()) std::memcpy(block, Pointer(), (std::min)(oldReservedCapacity, newReservedCapacity));
                    if (newReservedCapacity > oldReservedCapacity && Initialization() == HeapMemoryInitialization::Zero)
                        std::memset(static_cast<std::byte*>(block) + oldReservedCapacity, 0, newReservedCapacity - oldReservedCapacity);
                    Free(Pointer());
                    Pointer() = block;
                    return;
                }
            }
            void* pointer;
            if (Alignment() > __STDCPP_DEFAULT_NEW_ALIGNMENT__)
            {
                pointer = ::operator new(newReservedCapacity, std::align_val_t{Alignment()}, std::nothrow);
                if (pointer && Pointer())
                {
                    std::memcpy(pointer, Pointer(), (std::min)(oldReservedCapacity, newReservedCapacity));
                }
            }
            else
            {
                pointer = std::realloc(Pointer(), newReservedCapacity);
            }
            if (pointer == nullptr)
            {
                throw AllocationException("Could not allocate heap memory.", std::make_exception_ptr(std::bad_alloc{}));
            }
            if (newReservedCapacity > oldReservedCapacity && Initialization() != HeapMemoryInitialization::Uninitialized)
            {
                std::memset(static_cast<std::byte*>(pointer) + oldReservedCapacity, 0, newReservedCapacity - oldReservedCapacity);
            }
            if (Alignment() > __STDCPP_DEFAULT_NEW_ALIGNMENT__) Free(Pointer());
            Pointer() = pointer;
        }

        private: std::size_t ResourceAlignment() const noexcept
        {
            return Alignment() == 0 ? alignof(std::max_align_t) : Alignment();
        }

        private: void Free(void* pointer) noexcept
        {
            if (!pointer) return;
            if constexpr (HasInitializationOption)
            {
                if (this->_resource)
                {
                    this->_resource->deallocate(pointer, ReservedCapacity(), ResourceAlignment());
                    return;
                }
            }
            if (Alignment() > __STDCPP_DEFAULT_NEW_ALIGNMENT__)
            {
                ::operator delete(pointer, std::align_val_t{Alignment()});
            }
            else std::free(pointer);
        }

        public: ~BasicHeapResizableDirectMemory()
        {
            Free(Pointer());
        }
    };

    using HeapResizableDirectMemory = BasicHeapResizableDirectMemory<>;

    template <typename... TBase>
    using ConfigurableHeapResizableDirectMemory =
        BasicHeapResizableDirectMemory<Internal::HeapMemoryInitializationOption, TBase...>;
}
