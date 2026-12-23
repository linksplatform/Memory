#pragma once

#include <cstddef>
#include <string>
#include <utility>

#include "CFixedDirectMemory.h"
#include "FileMappedResizableDirectMemory.h"
#include "HeapResizableDirectMemory.h"

namespace Platform::Memory
{
    // Keep ownership, initialization and cleanup in the existing backends. Only the
    // constructor can change the used length, so dropping a view never trims a file.
    template <typename TStorage>
    class FixedDirectMemoryBase
    {
        TStorage _storage;

    protected:
        template <typename... TArgs>
        explicit FixedDirectMemoryBase(TArgs&&... args) : _storage(std::forward<TArgs>(args)...)
        {
            _storage.Resize(_storage.ReservedCapacity());
        }

        void FlushMapping() { _storage.Flush(); }

    public:
        FixedDirectMemoryBase(const FixedDirectMemoryBase&) = delete;
        FixedDirectMemoryBase& operator=(const FixedDirectMemoryBase&) = delete;

        static inline const std::size_t& MinimumCapacity = TStorage::MinimumCapacity;
        std::size_t Capacity() const { return _storage.Size(); }
        std::size_t Size() const { return Capacity(); }
        std::size_t size() const { return Size(); }
        void* Pointer() { return _storage.Pointer(); }
        const void* Pointer() const { return _storage.Pointer(); }
    };

    class HeapFixedDirectMemory final : public FixedDirectMemoryBase<HeapResizableDirectMemory>
    {
    public:
        explicit HeapFixedDirectMemory(std::size_t capacity = MinimumCapacity)
            : FixedDirectMemoryBase(capacity) {}
    };

    class FileMappedFixedDirectMemory final : public FixedDirectMemoryBase<FileMappedResizableDirectMemory>
    {
    public:
        explicit FileMappedFixedDirectMemory(const std::string& path, std::size_t capacity = MinimumCapacity)
            : FixedDirectMemoryBase(path, capacity) {}

        void Flush() { FlushMapping(); }
    };
}
