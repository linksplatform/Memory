#pragma once

#include <algorithm>
#include <cstddef>
#include <cstring>
#include <limits>
#include <optional>
#include <stdexcept>
#include <system_error>

#include "NativeVirtualMemoryReservation.h"
#include "ResizableDirectMemoryBase.h"

namespace Platform::Memory
{
    // Anonymous virtual memory. Reservations are page-rounded and grow geometrically.
    // The address stays fixed within the current address range. Specify maximumReservedCapacity
    // to use a fixed range that never relocates. Resizing to zero followed by ShrinkToFit releases
    // the range. Synchronize resizing and destruction with all uses of Pointer().
    //
    // A custom TReservation must own a range and implement the NativeVirtualMemoryReservation
    // operations. Commit must zero new pages. Commit/Decommit failures must leave the range usable
    // at its previous capacity, and Swap, move and destruction must be noexcept.
    template <typename TReservation, typename... TBase>
    class MappedVirtualResizableDirectMemory final
        : public ResizableDirectMemoryBase<MappedVirtualResizableDirectMemory<TReservation, TBase...>, TBase...>
    {
        using base = ResizableDirectMemoryBase<MappedVirtualResizableDirectMemory<TReservation, TBase...>, TBase...>;
        friend base;
        using typename base::capacity_t;

        static constexpr auto PreferredAddressSpace = sizeof(void*) == 8 ? 64u * 1024 * 1024 : 4u * 1024 * 1024;

        std::optional<capacity_t> _maximumCapacity;
        TReservation _reservation;

        public: using base::MinimumCapacity;
        public: using base::Pointer;
        public: using base::ReservedCapacity;
        public: using base::UsedCapacity;

        public: explicit MappedVirtualResizableDirectMemory(
            capacity_t minimumReservedCapacity = 0, std::optional<capacity_t> maximumReservedCapacity = std::nullopt)
        {
            if (maximumReservedCapacity)
            {
                if (*maximumReservedCapacity == 0)
                {
                    throw std::invalid_argument("Maximum virtual memory capacity must be positive.");
                }
                _maximumCapacity = RoundToPage(*maximumReservedCapacity);
            }
            this->Reserve(minimumReservedCapacity);
        }

        public: MappedVirtualResizableDirectMemory(const MappedVirtualResizableDirectMemory& other)
            : MappedVirtualResizableDirectMemory(other.ReservedCapacity(), other._maximumCapacity)
        {
            if (other.UsedCapacity() != 0)
            {
                std::memcpy(Pointer(), other.Pointer(), other.UsedCapacity());
            }
            this->Resize(other.UsedCapacity());
            this->GrowthStep(other.GrowthStep());
        }

        public: MappedVirtualResizableDirectMemory(MappedVirtualResizableDirectMemory&& other) noexcept
        {
            Swap(other);
        }

        public: MappedVirtualResizableDirectMemory& operator=(MappedVirtualResizableDirectMemory other) noexcept
        {
            Swap(other);
            return *this;
        }

        private: void Swap(MappedVirtualResizableDirectMemory& other) noexcept
        {
            base::Swap(other);
            _maximumCapacity.swap(other._maximumCapacity);
            _reservation.Swap(other._reservation);
        }

        private: static capacity_t CapacityLimit()
        {
            return static_cast<capacity_t>((std::numeric_limits<std::ptrdiff_t>::max)()) / MinimumCapacity * MinimumCapacity;
        }

        private: static capacity_t RoundToPage(capacity_t value)
        {
            if (value > CapacityLimit())
            {
                throw std::length_error("Virtual memory capacity exceeds the supported address space.");
            }
            return (value + (MinimumCapacity - 1)) / MinimumCapacity * MinimumCapacity;
        }

        private: capacity_t AdjustReservedCapacity(capacity_t oldCapacity, capacity_t requestedCapacity)
        {
            const auto capacity = RoundToPage(requestedCapacity);
            const auto limit = _maximumCapacity.value_or(CapacityLimit());
            if (capacity > limit)
            {
                throw std::length_error("Virtual memory capacity exceeds the fixed address range.");
            }
            if (capacity <= oldCapacity)
            {
                return capacity;
            }
            return oldCapacity <= limit / 2 ? (std::max)(capacity, oldCapacity * 2) : limit;
        }

        private: void OnReservedCapacityChanged(capacity_t oldCapacity, capacity_t newCapacity)
        {
            if (newCapacity == 0)
            {
                _reservation = TReservation{};
                Pointer() = nullptr;
            }
            else if (newCapacity < oldCapacity)
            {
                _reservation.Decommit(newCapacity, oldCapacity - newCapacity);
            }
            else if (newCapacity <= _reservation.Capacity())
            {
                _reservation.Commit(oldCapacity, newCapacity - oldCapacity);
            }
            else
            {
                auto replacement = ReserveAddressSpace(newCapacity);
                replacement.Commit(0, newCapacity);
                if (oldCapacity != 0)
                {
                    std::memcpy(replacement.Address(), Pointer(), oldCapacity);
                }
                _reservation.Swap(replacement);
                Pointer() = _reservation.Address();
            }
        }

        private: TReservation ReserveAddressSpace(capacity_t capacity)
        {
            const auto addressSpace = _maximumCapacity.value_or((std::max)(capacity, capacity_t{PreferredAddressSpace}));
            try
            {
                return TReservation(addressSpace);
            }
            catch (const std::system_error&)
            {
                if (_maximumCapacity || addressSpace == capacity)
                {
                    throw;
                }
                return TReservation(capacity);
            }
        }
    };

    template <typename... TBase>
    using BasicVirtualResizableDirectMemory = MappedVirtualResizableDirectMemory<NativeVirtualMemoryReservation, TBase...>;

    using VirtualResizableDirectMemory = BasicVirtualResizableDirectMemory<>;
}
