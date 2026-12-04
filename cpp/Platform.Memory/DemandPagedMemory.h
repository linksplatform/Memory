#pragma once

#include <cstddef>
#include <limits>
#include <span>
#include <stdexcept>
#include <system_error>

#if defined(_WIN32)
    #include <windows.h>
#else
    #include <cerrno>
    #include <sys/mman.h>
#endif

namespace Platform::Memory
{
    // Owns a fixed-capacity, zero-initialized virtual memory region. The operating system
    // provides physical pages on first access. On Windows, Bytes commits the requested range.
    class DemandPagedMemory final
    {
    public:
        explicit DemandPagedMemory(std::size_t capacity)
            : _capacity(capacity)
        {
            if (capacity == 0)
            {
                throw std::invalid_argument("Capacity must be positive.");
            }
            if (capacity > static_cast<std::size_t>((std::numeric_limits<std::ptrdiff_t>::max)()))
            {
                throw std::length_error("Capacity exceeds the supported address range.");
            }

        #if defined(_WIN32)
            auto* address = VirtualAlloc(nullptr, capacity, MEM_RESERVE, PAGE_READWRITE);
            if (address == nullptr)
            {
                throw std::system_error(static_cast<int>(GetLastError()), std::system_category(), "VirtualAlloc(MEM_RESERVE)");
            }
        #else
            auto* address = mmap(nullptr, capacity, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANONYMOUS, -1, 0);
            if (address == MAP_FAILED)
            {
                throw std::system_error(errno, std::generic_category(), "mmap");
            }
        #endif
            _address = static_cast<std::byte*>(address);
        }

        DemandPagedMemory(const DemandPagedMemory&) = delete;
        DemandPagedMemory& operator=(const DemandPagedMemory&) = delete;

        ~DemandPagedMemory()
        {
        #if defined(_WIN32)
            VirtualFree(_address, 0, MEM_RELEASE);
        #else
            munmap(_address, _capacity);
        #endif
        }

        std::size_t Capacity() const noexcept
        {
            return _capacity;
        }

        // Spans and any pointers derived from them are valid within their range while this
        // owner is alive. The caller coordinates overlapping access and destruction.
        std::span<std::byte> Bytes(std::size_t offset, std::size_t length)
        {
            if (offset > _capacity || length > _capacity - offset)
            {
                throw std::out_of_range("The requested byte range exceeds the region.");
            }
            if (length == 0)
            {
                return {};
            }

            auto* start = _address + offset;
        #if defined(_WIN32)
            if (VirtualAlloc(start, length, MEM_COMMIT, PAGE_READWRITE) == nullptr)
            {
                throw std::system_error(static_cast<int>(GetLastError()), std::system_category(), "VirtualAlloc(MEM_COMMIT)");
            }
        #endif
            return {start, length};
        }

    private:
        std::byte* _address;
        std::size_t _capacity;
    };
}
