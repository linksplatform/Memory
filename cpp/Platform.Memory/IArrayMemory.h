#pragma once

#include <cstddef>
#include <utility>

#include "IMemory.h"

namespace Platform::Memory
{
    template <typename ...> class IArrayMemory;

    // Mirrors the C# IArrayMemory<TElement>: Size() is inherited from IMemory and reports bytes,
    // Length() reports the number of complete elements, and Get/Set implement the C# indexer.
    // Get throws std::out_of_range when index >= Length(), like the C# indexer throws
    // ArgumentOutOfRangeException. Reads are const, so a const IArrayMemory can be read but not
    // written.
    //
    // operator[] on the interface is the C# indexer: the const overload returns a copy of the
    // element (through Get), and the non-const overload returns a Reference proxy that reads
    // through Get and writes through Set, so both are bounds-checked like Get and Set.
    // Implementations hide these with an operator[] suited to their storage (for example a plain
    // reference for in-memory arrays), so code that knows the concrete type gets direct access.
    template <typename TElement> class IArrayMemory<TElement> : public IMemory
    {
    public:
        virtual std::size_t Length() const = 0;

        virtual TElement Get(std::size_t index) const = 0;

        virtual void Set(std::size_t index, TElement value) = 0;

        std::size_t length() const { return Length(); }

        // Element proxy returned by the non-const operator[]: converts to TElement through Get and
        // assigns through Set.
        class Reference
        {
            IArrayMemory& _memory;
            std::size_t _index;

        public:
            Reference(IArrayMemory& memory, std::size_t index) noexcept : _memory(memory), _index(index) {}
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
