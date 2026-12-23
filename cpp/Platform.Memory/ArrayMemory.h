#pragma once

#include <cstddef>
#include <stdexcept>
#include <utility>
#include <vector>

#include "IArrayMemory.h"

namespace Platform::Memory
{
    // An in-memory array of TElement values. TBase is the optional list of interfaces to implement
    // (issue #75): ArrayMemory<TElement> derives from no interface and is used through the
    // CArrayMemory concept, and ArrayMemory<TElement, IArrayMemory<TElement>> can also be used
    // through an IArrayMemory<TElement> reference.
    template <typename ...> class ArrayMemory;
    template <typename TElement, typename... TBase> class ArrayMemory<TElement, TBase...> : public TBase...
    {
        private: std::vector<TElement> _array{};

        private: void EnsureIndex(std::size_t index) const
        {
            if (index >= _array.size())
            {
                throw std::out_of_range("Array memory index must be less than Length().");
            }
        }

        public: std::size_t Size() const
        {
            return _array.size() * sizeof(TElement);
        }

        public: std::size_t size() const { return Size(); }

        public: std::size_t Length() const
        {
            return _array.size();
        }

        public: std::size_t length() const { return Length(); }

        public: TElement Get(std::size_t index) const
        {
            EnsureIndex(index);
            return _array[index];
        }

        public: void Set(std::size_t index, TElement value)
        {
            EnsureIndex(index);
            _array[index] = std::move(value);
        }

        public: TElement& operator[](std::size_t index) { return _array[index]; }
        public: const TElement& operator[](std::size_t index) const { return _array[index]; }

        public: ArrayMemory() = default;

        public: explicit ArrayMemory(std::size_t length) : _array(length) {}
    };
}
