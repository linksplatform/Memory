#pragma once

#include <cstddef>
#include <stdexcept>
#include <utility>
#include <vector>

#include "IArrayMemory.h"

namespace Platform::Memory
{
    template <typename ...> class ArrayMemory;
    template <typename TElement> class ArrayMemory<TElement> : public IArrayMemory<TElement>
    {
        private: std::vector<TElement> _array{};

        private: void EnsureIndex(std::size_t index) const
        {
            if (index >= _array.size())
            {
                throw std::out_of_range("Array memory index must be less than Length().");
            }
        }

        public: std::size_t Size() const override
        {
            return _array.size() * sizeof(TElement);
        }

        public: std::size_t Length() const override
        {
            return _array.size();
        }

        public: TElement Get(std::size_t index) const override
        {
            EnsureIndex(index);
            return _array[index];
        }

        public: void Set(std::size_t index, TElement value) override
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
