#pragma once

#include <cstddef>
#include <cstring>
#include <format>
#include <memory>
#include <stdexcept>
#include <string>
#include <type_traits>
#include <utility>

#include "CDirectMemory.h"
#include "IArrayMemory.h"
#include "IDirectMemory.h"

namespace Platform::Memory
{
    template <typename ...> class DirectMemoryAsArrayMemoryAdapter;

    // Views a direct memory block of type TMemory as an array of TElement values. The adapter does
    // not own the block: the wrapped memory must outlive the adapter. Size() is the current byte
    // size of the block and Length() is the number of complete elements in it, so the adapter
    // follows later changes to UsedCapacity().
    //
    // The C# class is constrained with `where TElement : struct`. Elements are read and written as
    // raw bytes, so in C++ TElement must be trivially copyable; other types select the undefined
    // primary template and fail to compile.
    //
    // TMemory is any CDirectMemory type, for example HeapResizableDirectMemory, or IDirectMemory to
    // wrap any memory that implements that interface. TBase is the optional list of interfaces to
    // implement (issue #75): with no TBase the adapter derives from no interface and is used
    // through the CArrayMemory and CDirectMemory concepts. List IArrayMemory<TElement> and
    // IDirectMemory as TBase to also use it through those interfaces.
    template <typename TElement, typename TMemory, typename... TBase>
        requires std::is_trivially_copyable_v<TElement> && CDirectMemory<TMemory>
    class DirectMemoryAsArrayMemoryAdapter<TElement, TMemory, TBase...> : public TBase...
    {
        using pointer_t = void*;

        private: TMemory& _memory;

        private: std::size_t CheckedOffset(std::size_t index) const
        {
            if (index >= Length())
            {
                throw std::out_of_range("Direct memory array index must be less than Length().");
            }
            return index * sizeof(TElement);
        }

        public: std::size_t Size() const
        {
            return _memory.Size();
        }

        public: std::size_t size() const { return Size(); }

        public: std::size_t Length() const
        {
            return Size() / sizeof(TElement);
        }

        public: std::size_t length() const { return Length(); }

        public: pointer_t& Pointer()
        {
            return _memory.Pointer();
        }

        public: const pointer_t& Pointer() const
        {
            return std::as_const(_memory).Pointer();
        }

        // Description for diagnostics, like ObjectName in the C# class.
        public: std::string ObjectName() const
        {
            return std::format("Array as memory block at '{}' address.", static_cast<const void*>(Pointer()));
        }

        public: TElement Get(std::size_t index) const
        {
            const auto offset = CheckedOffset(index);
            TElement value;
            std::memcpy(std::addressof(value), static_cast<const std::byte*>(Pointer()) + offset, sizeof(TElement));
            return value;
        }

        public: void Set(std::size_t index, TElement value)
        {
            const auto offset = CheckedOffset(index);
            std::memcpy(static_cast<std::byte*>(Pointer()) + offset, std::addressof(value), sizeof(TElement));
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

        public: explicit DirectMemoryAsArrayMemoryAdapter(TMemory& memory)
            : _memory(memory)
        {
            if (memory.Size() % sizeof(TElement) != 0)
            {
                throw std::invalid_argument("Invalid memory argument: Memory is not aligned to element size.");
            }
        }
    };
}
