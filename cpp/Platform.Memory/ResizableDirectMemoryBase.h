#pragma once

#include <cstddef>
#include <limits>
#include <optional>
#include <stdexcept>
#include <type_traits>
#include <utility>

// Lets IResizableDirectMemory be passed as TBase after including any resizable memory header.
#include "IResizableDirectMemory.h"

#if defined(_WIN32)
    #include <windows.h>
#else
    #include <unistd.h>
#endif

namespace Platform::Memory
{
    namespace Internal
    {
        inline std::size_t page_size() noexcept
        {
            std::size_t page_size;
        #if defined(_WIN32)
            SYSTEM_INFO sSysInfo;
            GetSystemInfo(&sSysInfo);
            page_size = sSysInfo.dwPageSize;
        #elif defined(PAGESIZE)
            page_size = PAGESIZE;
        #else
            page_size = sysconf(_SC_PAGESIZE);
        #endif
            return page_size;
        }

        inline auto PageSize = page_size();
    }

    // Shared capacity bookkeeping for resizable direct memories. TSelf is the derived class
    // (CRTP): a reservation change calls TSelf::OnReservedCapacityChanged without virtual
    // dispatch. TBase is the optional list of interfaces to implement (issue #75): with no TBase
    // the class has no virtual functions and is used through the CResizableDirectMemory concept;
    // with IResizableDirectMemory in TBase the same members also override the interface.
    template <typename TSelf, typename... TBase>
    class ResizableDirectMemoryBase : public TBase...
    {
        protected: using pointer_t = void*;
        protected: using capacity_t = std::size_t;

        // Read from the system directly rather than from Internal::PageSize: static members of
        // class templates have no initialization order relative to other variables.
        public: inline static const std::size_t MinimumCapacity = Internal::page_size();

        private: pointer_t _pointer = nullptr;
        private: capacity_t _reservedCapacity = 0;
        private: capacity_t _usedCapacity = 0;
        private: capacity_t _growthStep = 1;

        public: std::size_t Size() const
        {
            return UsedCapacity();
        }

        public: std::size_t size() const
        {
            return Size();
        }

        public: bool IsReadOnly() const
        {
            if constexpr (requires(const TSelf& self) { self.ReadOnlyMode(); })
            {
                return static_cast<const TSelf&>(*this).ReadOnlyMode();
            }
            return false;
        }

        protected: void InitializeReadOnly(capacity_t size)
        {
            _reservedCapacity = _usedCapacity = size;
        }

        public: pointer_t& Pointer()
        {
            return _pointer;
        }

        public: const pointer_t& Pointer() const
        {
            return _pointer;
        }

        public: capacity_t ReservedCapacity() const
        {
            return _reservedCapacity;
        }

        public: [[deprecated("Use Reserve(additional) or ShrinkToFit().")]] void ReservedCapacity(capacity_t value)
        {
            ChangeReservation(value);
        }

        // Backend page rounding still applies to exact requests.
        public: void SetCapacity(capacity_t value) { ChangeReservation(value, std::nullopt, true); }

        private: void ChangeReservation(capacity_t value, std::optional<capacity_t> newUsedCapacity = std::nullopt,
                                        bool exact = false)
        {
            if (value < _usedCapacity)
            {
                throw CapacityBelowUsedException(value, _usedCapacity);
            }
            if (IsReadOnly() && value != _reservedCapacity)
            {
                throw std::logic_error("The memory is read-only.");
            }
            if (value != _reservedCapacity)
            {
                if (!exact && value > _reservedCapacity)
                {
                    const auto remainder = (value - _reservedCapacity) % _growthStep;
                    const auto padding = remainder == 0 ? 0 : _growthStep - remainder;
                    if (padding > (std::numeric_limits<capacity_t>::max)() - value)
                    {
                        throw CapacityOverflowException("Growth step would exceed the maximum reserved capacity.");
                    }
                    value += padding;
                }
                if constexpr (requires(TSelf& self) { self.AdjustReservedCapacity(_reservedCapacity, value); })
                {
                    value = static_cast<TSelf&>(*this).AdjustReservedCapacity(_reservedCapacity, value);
                    if (value == _reservedCapacity)
                    {
                        return;
                    }
                }
                if constexpr (std::is_base_of_v<ResizableDirectMemoryNotifications, ResizableDirectMemoryBase>)
                {
                    this->ResizeAndNotify(_pointer, _reservedCapacity, value,
                        [this, value, newUsedCapacity] { CommitReservation(value, newUsedCapacity); });
                }
                else
                {
                    CommitReservation(value, newUsedCapacity);
                }
            }
        }

        // A growth request adds the smallest whole number of steps to the current
        // reservation that reaches the requested capacity. The default step is one byte.
        public: capacity_t GrowthStep() const
        {
            return _growthStep;
        }

        public: void GrowthStep(capacity_t value)
        {
            if (value == 0)
            {
                throw std::invalid_argument("Growth step must be positive.");
            }
            _growthStep = value;
        }

        // Makes room for additional bytes beyond UsedCapacity(), following GrowthStep().
        // UsedCapacity() stays the same.
        public: void Reserve(capacity_t additional)
        {
            const auto required = Internal::RequiredCapacity(_usedCapacity, additional);
            if (required > _reservedCapacity)
            {
                ChangeReservation(required);
            }
        }

        // Changes the used byte count. Shrinking leaves the reservation available for future growth.
        public: void Resize(capacity_t size)
        {
            if (IsReadOnly() && size != _usedCapacity)
            {
                throw std::logic_error("The memory is read-only.");
            }
            if (size > _reservedCapacity)
            {
                ChangeReservation(size, size);
            }
            else
            {
                _usedCapacity = size;
            }
        }

        public: void ShrinkToFit()
        {
            ChangeReservation(_usedCapacity);
        }

        public: bool TryGrow(capacity_t additional)
        {
            if (additional > _reservedCapacity - _usedCapacity || (IsReadOnly() && additional != 0))
            {
                return false;
            }
            _usedCapacity += additional;
            return true;
        }

        private: void CommitReservation(capacity_t value, std::optional<capacity_t> newUsedCapacity)
        {
            static_cast<TSelf&>(*this).OnReservedCapacityChanged(_reservedCapacity, value);
            _reservedCapacity = value;
            _usedCapacity = newUsedCapacity.value_or(_usedCapacity);
        }

        public: capacity_t UsedCapacity() const
        {
            return _usedCapacity;
        }

        public: [[deprecated("Use Resize(size).")]] void UsedCapacity(capacity_t value)
        {
            if (value > _reservedCapacity)
            {
                throw OverGrowException(value - _usedCapacity, _reservedCapacity - _usedCapacity);
            }
            Resize(value);
        }

        // Exchanges the block, capacities and growth step with another instance. Derived classes that own
        // their block use this to implement move construction and copy-and-swap assignment.
        protected: void Swap(ResizableDirectMemoryBase& other) noexcept
        {
            std::swap(_pointer, other._pointer);
            std::swap(_reservedCapacity, other._reservedCapacity);
            std::swap(_usedCapacity, other._usedCapacity);
            std::swap(_growthStep, other._growthStep);
        }

        // The destructor is virtual only when an interface in TBase declares a virtual destructor.
        protected: ~ResizableDirectMemoryBase() = default;
    };
}
