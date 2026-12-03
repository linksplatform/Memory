#pragma once

#include <cstddef>
#include <cstring>
#include <memory>
#include <stdexcept>
#include <type_traits>
#include <utility>

#include "IArrayMemory.h"
#include "IDirectMemory.h"

namespace Platform::Memory
{
    template <typename ...> class DirectMemoryAsArrayMemoryAdapter;

    // Views an IDirectMemory block as an array of TElement values. The adapter does not own the
    // block: the wrapped memory must outlive the adapter. Size() is the current byte size of the
    // block and Length() is the number of complete elements in it, so the adapter follows later
    // changes to UsedCapacity().
    template <typename TElement> class DirectMemoryAsArrayMemoryAdapter<TElement> :
        public IArrayMemory<TElement>, public IDirectMemory
    {
        static_assert(std::is_trivially_copyable_v<TElement>, "DirectMemoryAsArrayMemoryAdapter requires trivially copyable elements.");

        using IDirectMemory::pointer_t;

        private: IDirectMemory& _memory;

        private: std::byte* ElementAddress(std::size_t index)
        {
            if (index >= Length())
            {
                throw std::out_of_range("Direct memory array index must be less than Length().");
            }
            return static_cast<std::byte*>(_memory.Pointer()) + index * sizeof(TElement);
        }

        public: std::size_t Size() final
        {
            return _memory.Size();
        }

        public: std::size_t Length() final
        {
            return Size() / sizeof(TElement);
        }

        public: pointer_t& Pointer() final
        {
            return _memory.Pointer();
        }

        public: const pointer_t& Pointer() const final
        {
            return std::as_const(_memory).Pointer();
        }

        public: TElement Get(std::size_t index) final
        {
            TElement value;
            std::memcpy(std::addressof(value), ElementAddress(index), sizeof(TElement));
            return value;
        }

        public: void Set(std::size_t index, TElement value) final
        {
            std::memcpy(ElementAddress(index), std::addressof(value), sizeof(TElement));
        }

        // Unchecked access, like the subscript operator of std::vector. Use Get and Set for
        // bounds-checked access.
        public: TElement& operator[](std::size_t index)
        {
            return static_cast<TElement*>(_memory.Pointer())[index];
        }

        public: const TElement& operator[](std::size_t index) const
        {
            return static_cast<const TElement*>(std::as_const(_memory).Pointer())[index];
        }

        public: explicit DirectMemoryAsArrayMemoryAdapter(IDirectMemory& memory)
            : _memory(memory)
        {
            if (memory.Size() % sizeof(TElement) != 0)
            {
                throw std::invalid_argument("Invalid memory argument: Memory is not aligned to element size.");
            }
        }
    };
}
