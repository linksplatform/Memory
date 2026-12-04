#pragma once

#include <array>
#include <bit>
#include <cstddef>
#include <cstring>
#include <limits>
#include <stdexcept>
#include <type_traits>
#include <utility>

#include "IArrayMemory.h"
#include "VirtualResizableDirectMemory.h"

namespace Platform::Memory
{
    // A fixed-capacity, initially zero-filled anonymous array. Elements must be trivially copyable
    // and have a valid all-zero representation. Get, Set and indexing check bounds.
    template <typename TElement, typename TReservation, typename... TBase>
        requires std::is_trivially_copyable_v<TElement>
    class MappedVirtualArrayMemory : public TBase...
    {
        MappedVirtualResizableDirectMemory<TReservation> _memory;
        std::size_t _capacity;

        private: static std::size_t CheckedCapacityBytes(std::size_t capacity, std::size_t initialLength)
        {
            if (initialLength > capacity)
            {
                throw std::invalid_argument("Initial virtual array length exceeds its capacity.");
            }
            return BytesFor(capacity);
        }

        private: static std::size_t BytesFor(std::size_t length)
        {
            if (length > static_cast<std::size_t>((std::numeric_limits<std::ptrdiff_t>::max)()) / sizeof(TElement))
            {
                throw std::length_error("Virtual array length exceeds the supported address space.");
            }
            return length * sizeof(TElement);
        }

        private: std::size_t CheckedOffset(std::size_t index) const
        {
            if (index >= Length())
            {
                throw std::out_of_range("Virtual memory array index must be less than Length().");
            }
            return index * sizeof(TElement);
        }

        // Copy values through their byte representation, as the anonymous mapping holds raw storage.
        class Element
        {
            MappedVirtualArrayMemory& _array;
            std::size_t _index;

            public: Element(MappedVirtualArrayMemory& array, std::size_t index) : _array(array), _index(index) {}

            public: operator TElement() const { return _array.Get(_index); }

            public: Element& operator=(const Element& other) { return *this = static_cast<TElement>(other); }

            public: Element& operator=(TElement value)
            {
                _array.Set(_index, value);
                return *this;
            }
        };

        public: explicit MappedVirtualArrayMemory(std::size_t length = 0) : MappedVirtualArrayMemory(length, length) {}

        public: MappedVirtualArrayMemory(std::size_t capacity, std::size_t initialLength)
            : _memory(CheckedCapacityBytes(capacity, initialLength), capacity == 0 ? std::nullopt : std::optional{BytesFor(capacity)}),
              _capacity(capacity)
        {
            _memory.Resize(BytesFor(initialLength));
        }

        public: MappedVirtualArrayMemory(const MappedVirtualArrayMemory&) = default;

        public: MappedVirtualArrayMemory(MappedVirtualArrayMemory&& other) noexcept
            : _memory(std::move(other._memory)), _capacity(std::exchange(other._capacity, 0)) {}

        public: MappedVirtualArrayMemory& operator=(MappedVirtualArrayMemory other) noexcept
        {
            _memory = std::move(other._memory);
            _capacity = other._capacity;
            return *this;
        }

        public: std::size_t Size() const { return _memory.Size(); }
        public: std::size_t size() const { return Size(); }
        public: std::size_t Length() const { return Size() / sizeof(TElement); }
        public: std::size_t length() const { return Length(); }
        public: std::size_t Capacity() const { return _capacity; }

        public: void Resize(std::size_t length, TElement fill = {})
        {
            if (length > Capacity())
            {
                throw std::out_of_range("Virtual array length exceeds its capacity.");
            }
            auto* bytes = static_cast<std::byte*>(_memory.Pointer());
            for (auto index = Length(); index < length; ++index)
            {
                std::memcpy(bytes + index * sizeof(TElement), &fill, sizeof(fill));
            }
            _memory.Resize(BytesFor(length));
        }

        public: TElement Get(std::size_t index) const
        {
            const auto offset = CheckedOffset(index);
            std::array<std::byte, sizeof(TElement)> bytes;
            std::memcpy(bytes.data(), static_cast<const std::byte*>(_memory.Pointer()) + offset, bytes.size());
            return std::bit_cast<TElement>(bytes);
        }

        public: void Set(std::size_t index, TElement value)
        {
            const auto offset = CheckedOffset(index);
            std::memcpy(static_cast<std::byte*>(_memory.Pointer()) + offset, &value, sizeof(value));
        }

        public: TElement operator[](std::size_t index) const { return Get(index); }
        public: Element operator[](std::size_t index) { return Element(*this, index); }
    };

    template <typename TElement, typename... TBase>
    using VirtualArrayMemory = MappedVirtualArrayMemory<TElement, NativeVirtualMemoryReservation, TBase...>;
}
