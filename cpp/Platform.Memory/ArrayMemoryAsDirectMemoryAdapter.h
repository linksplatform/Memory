#pragma once

#include <cstddef>
#include <memory>
#include <span>
#include <stdexcept>
#include <type_traits>

#include "ArrayMemory.h"
#include "CArrayMemory.h"
#include "IDirectMemory.h"

namespace Platform::Memory
{
    // Borrow contiguous storage. The array must outlive the view and must not be
    // moved or assigned while borrowed. vector<bool> has no addressable elements.
    template <typename TElement, typename... TBase>
        requires std::is_trivially_copyable_v<TElement> && (!std::is_same_v<TElement, bool>)
    class ArrayMemoryAsDirectMemoryAdapter : public TBase...
    {
        void* _pointer;
        std::size_t _size;

    public:
        template <typename... TArrayBase>
        explicit ArrayMemoryAsDirectMemoryAdapter(ArrayMemory<TElement, TArrayBase...>& source)
            : _pointer(source.Length() == 0 ? nullptr : std::addressof(source[0])), _size(source.Size()) {}

        explicit ArrayMemoryAsDirectMemoryAdapter(std::span<TElement> source)
            : _pointer(source.data()), _size(source.size_bytes()) {}

        std::size_t Capacity() const { return _size; }
        std::size_t Size() const { return _size; }
        std::size_t size() const { return Size(); }
        void*& Pointer() { return _pointer; }
        void* const& Pointer() const { return _pointer; }
    };

    // Snapshot complete elements of an arbitrary CArrayMemory. Call SyncToArrayMemory
    // explicitly so I/O errors can propagate without throwing from a destructor.
    template <typename TElement, typename TMemory = IArrayMemory<TElement>, typename... TBase>
        requires std::is_trivially_copyable_v<TElement> && CArrayMemory<TMemory, TElement>
    class ArrayMemoryAsDirectMemoryAdapterGeneral : public TBase...
    {
        TMemory& _source;
        std::size_t _length;
        std::unique_ptr<TElement[]> _snapshot;
        void* _pointer;
        bool _isReadOnly;

    public:
        explicit ArrayMemoryAsDirectMemoryAdapterGeneral(TMemory& source, bool isReadOnly = false)
            : _source(source), _length(source.Length()),
              _snapshot(_length == 0 ? nullptr : std::make_unique<TElement[]>(_length)),
              _pointer(_snapshot.get()), _isReadOnly(isReadOnly)
        {
            for (std::size_t i = 0; i < _length; ++i)
            {
                _snapshot[i] = source.Get(i);
            }
        }

        ArrayMemoryAsDirectMemoryAdapterGeneral(const ArrayMemoryAsDirectMemoryAdapterGeneral&) = delete;
        ArrayMemoryAsDirectMemoryAdapterGeneral& operator=(const ArrayMemoryAsDirectMemoryAdapterGeneral&) = delete;

        std::size_t Size() const { return _length * sizeof(TElement); }
        std::size_t size() const { return Size(); }
        void*& Pointer() { return _pointer; }
        void* const& Pointer() const { return _pointer; }
        bool IsReadOnly() const { return _isReadOnly; }

        void SyncToArrayMemory()
        {
            if (_isReadOnly)
            {
                return;
            }
            if (_source.Length() != _length)
            {
                throw std::logic_error("The source length changed while the snapshot was in use.");
            }
            for (std::size_t i = 0; i < _length; ++i)
            {
                _source.Set(i, _snapshot[i]);
            }
        }
    };
}
