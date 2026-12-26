#pragma once

#include <cstddef>
#include <functional>
#include <limits>
#include <stdexcept>
#include <utility>

#include "IArrayMemory.h"

namespace Platform::Memory
{
    /// Computes each element on demand. Only the callbacks can retain writes.
    /// Include IArrayMemory<TElement> in TBase for virtual dispatch.
    template <typename TElement, typename... TBase>
    class FunctionArrayMemory : public TBase...
    {
        std::size_t _length;
        std::function<TElement(std::size_t)> _read;
        std::function<void(std::size_t, TElement)> _write;

        void CheckIndex(std::size_t index) const
        {
            if (index >= _length)
                throw std::out_of_range("Function array index must be less than Length().");
        }

    public:
        /// Creates a view without allocating its logical contents. Omit write for read-only access.
        FunctionArrayMemory(std::size_t length, std::function<TElement(std::size_t)> read,
                            std::function<void(std::size_t, TElement)> write = {})
            : _length(length), _read(std::move(read)), _write(std::move(write))
        {
            if (!_read)
                throw std::invalid_argument("A read callback is required.");
            if (length > (std::numeric_limits<std::size_t>::max)() / sizeof(TElement))
                throw std::length_error("Function array byte size exceeds size_t.");
        }

        std::size_t Length() const noexcept { return _length; }
        std::size_t length() const noexcept { return Length(); }
        std::size_t Size() const noexcept { return _length * sizeof(TElement); }
        std::size_t size() const noexcept { return Size(); }
        bool CanWrite() const noexcept { return static_cast<bool>(_write); }

        TElement Get(std::size_t index) const
        {
            CheckIndex(index);
            return _read(index);
        }

        void Set(std::size_t index, TElement value)
        {
            CheckIndex(index);
            if (!_write)
                throw std::logic_error("The function array is read-only.");
            _write(index, std::move(value));
        }

        class Reference
        {
            FunctionArrayMemory& _memory;
            std::size_t _index;

        public:
            Reference(FunctionArrayMemory& memory, std::size_t index) noexcept : _memory(memory), _index(index) {}
            Reference(const Reference&) = default;
            operator TElement() const { return _memory.Get(_index); }

            Reference& operator=(TElement value)
            {
                _memory.Set(_index, std::move(value));
                return *this;
            }

            Reference& operator=(const Reference& other)
            {
                return *this = static_cast<TElement>(other);
            }
        };

        Reference operator[](std::size_t index) noexcept { return Reference(*this, index); }
        TElement operator[](std::size_t index) const { return Get(index); }
    };
}
