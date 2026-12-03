#pragma once

#include <cstddef>
#include <cstring>
#include <format>
#include <memory>
#include <stdexcept>
#include <string>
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
    //
    // The C# class is constrained with `where TElement : struct`. Elements are read and written as
    // raw bytes, so in C++ TElement must be trivially copyable; other types select the undefined
    // primary template and fail to compile.
    template <typename TElement>
        requires std::is_trivially_copyable_v<TElement>
    class DirectMemoryAsArrayMemoryAdapter<TElement> : public IArrayMemory<TElement>, public IDirectMemory
    {

        using IDirectMemory::pointer_t;

        private: IDirectMemory& _memory;

        private: void EnsureIndex(std::size_t index) const
        {
            if (index >= Length())
            {
                throw std::out_of_range("Direct memory array index must be less than Length().");
            }
        }

        public: std::size_t Size() const final
        {
            return _memory.Size();
        }

        public: std::size_t Length() const final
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

        // Description for diagnostics, like ObjectName in the C# class.
        public: std::string ObjectName() const
        {
            return std::format("Array as memory block at '{}' address.", static_cast<const void*>(Pointer()));
        }

        public: TElement Get(std::size_t index) const final
        {
            EnsureIndex(index);
            TElement value;
            std::memcpy(std::addressof(value), static_cast<const std::byte*>(Pointer()) + index * sizeof(TElement), sizeof(TElement));
            return value;
        }

        public: void Set(std::size_t index, TElement value) final
        {
            EnsureIndex(index);
            std::memcpy(static_cast<std::byte*>(Pointer()) + index * sizeof(TElement), std::addressof(value), sizeof(TElement));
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
