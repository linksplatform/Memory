#pragma once

#include <cstddef>
#include <functional>
#include <limits>
#include <memory>
#include <stdexcept>
#include <utility>

#include "CapacityErrors.h"

#ifdef _WIN32
#include <windows.h>
#else
#include <sys/mman.h>
#include <unistd.h>
#endif

namespace Platform::Memory
{
    enum class FileAccess { Read, ReadWrite };
#ifdef _WIN32
    using NativeFileHandle = HANDLE;
#else
    using NativeFileHandle = int;
#endif

    // Movable RAII owner of a view; it never closes the caller's file handle or flushes on unmap.
    class FileMapping
    {
        std::unique_ptr<void, std::function<void(void*)>> _view{nullptr, [](void*) {}};
        std::size_t _capacity = 0;
        bool _readOnly = false;
    public:
        FileMapping() = default;
        FileMapping(void* data, std::size_t capacity, bool readOnly, std::function<void(void*)> unmap)
            : _view(data, std::move(unmap)), _capacity(capacity), _readOnly(readOnly) {}
        FileMapping(FileMapping&&) noexcept = default;
        FileMapping& operator=(FileMapping&&) noexcept = default;
        FileMapping(const FileMapping&) = delete;
        FileMapping& operator=(const FileMapping&) = delete;
        void* Data() const noexcept { return _view.get(); }
        std::size_t Capacity() const noexcept { return _capacity; }
        bool IsReadOnly() const noexcept { return _readOnly; }
        void* Release() noexcept { return _view.release(); }

        static void ValidateAccess(FileAccess access)
        {
            if (access != FileAccess::Read && access != FileAccess::ReadWrite)
                throw std::invalid_argument("A file mapping requires read or read/write access.");
        }
        static void ValidateCapacity(std::size_t capacity)
        {
            if (capacity == 0) throw std::invalid_argument("Mapping capacity must be positive.");
            if (capacity > static_cast<std::size_t>((std::numeric_limits<std::ptrdiff_t>::max)()))
                throw CapacityOverflowException("Mapping exceeds the addressable size.");
        }
        static bool HasFlushRange(const FileMapping& view, std::size_t offset, std::size_t length)
        {
            if (!view.Data()) throw std::logic_error("The mapped view is closed.");
            if (offset > view.Capacity() || length > view.Capacity() - offset)
                throw std::out_of_range("The flush range exceeds the mapped view.");
            return length != 0;
        }
    };
}
