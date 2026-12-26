#pragma once

#include <cerrno>
#include <cstddef>
#include <limits>
#include <stdexcept>
#include <system_error>
#include <utility>

#if defined(_WIN32)
    #include <windows.h>
#else
    #include <sys/mman.h>
#endif

#include "ResizableDirectMemoryBase.h"

namespace Platform::Memory
{
    // Owns a page-aligned anonymous address range. Capacity and address stay fixed until release.
    class NativeVirtualMemoryReservation
    {
        private: std::byte* _address = nullptr;
        private: std::size_t _capacity = 0;

        public: NativeVirtualMemoryReservation() = default;

        public: explicit NativeVirtualMemoryReservation(std::size_t capacity)
        {
            if (capacity == 0 || capacity % Internal::page_size() != 0 ||
                capacity > static_cast<std::size_t>((std::numeric_limits<std::ptrdiff_t>::max)()))
            {
                throw std::invalid_argument("The virtual address range must fit the address space and consist of whole pages.");
            }
        #if defined(_WIN32)
            auto* address = VirtualAlloc(nullptr, capacity, MEM_RESERVE, PAGE_NOACCESS);
            if (address == nullptr)
            {
                throw std::system_error(GetLastError(), std::system_category(), "VirtualAlloc (MEM_RESERVE)");
            }
        #else
            auto* address = mmap(nullptr, capacity, PROT_NONE, MAP_PRIVATE | MAP_ANONYMOUS, -1, 0);
            if (address == MAP_FAILED)
            {
                throw std::system_error(errno, std::generic_category(), "mmap");
            }
        #endif
            _address = static_cast<std::byte*>(address);
            _capacity = capacity;
        }

        public: NativeVirtualMemoryReservation(NativeVirtualMemoryReservation&& other) noexcept
        {
            Swap(other);
        }

        public: NativeVirtualMemoryReservation& operator=(NativeVirtualMemoryReservation other) noexcept
        {
            Swap(other);
            return *this;
        }

        public: std::byte* Address() const noexcept { return _address; }

        public: std::size_t Capacity() const noexcept { return _capacity; }

        public: void Commit(std::size_t offset, std::size_t length)
        {
            CheckRange(offset, length);
        #if defined(_WIN32)
            if (VirtualAlloc(_address + offset, length, MEM_COMMIT, PAGE_READWRITE) == nullptr)
            {
                throw std::system_error(GetLastError(), std::system_category(), "VirtualAlloc (MEM_COMMIT)");
            }
        #else
            if (mprotect(_address + offset, length, PROT_READ | PROT_WRITE) != 0)
            {
                throw std::system_error(errno, std::generic_category(), "mprotect");
            }
        #endif
        }

        public: void Decommit(std::size_t offset, std::size_t length)
        {
            CheckRange(offset, length);
        #if defined(_WIN32)
            if (VirtualFree(_address + offset, length, MEM_DECOMMIT) == 0)
            {
                throw std::system_error(GetLastError(), std::system_category(), "VirtualFree (MEM_DECOMMIT)");
            }
        #else
            // Replace only pages inside our own range. New anonymous pages read as zero after Commit.
            if (mmap(_address + offset, length, PROT_NONE, MAP_PRIVATE | MAP_ANONYMOUS | MAP_FIXED, -1, 0) == MAP_FAILED)
            {
                throw std::system_error(errno, std::generic_category(), "mmap (MAP_FIXED)");
            }
        #endif
        }

        public: void Swap(NativeVirtualMemoryReservation& other) noexcept
        {
            std::swap(_address, other._address);
            std::swap(_capacity, other._capacity);
        }

        public: ~NativeVirtualMemoryReservation()
        {
            if (_address != nullptr)
            {
            #if defined(_WIN32)
                VirtualFree(_address, 0, MEM_RELEASE);
            #else
                munmap(_address, _capacity);
            #endif
            }
        }

        private: void CheckRange(std::size_t offset, std::size_t length) const
        {
            const auto pageSize = Internal::page_size();
            if (offset > _capacity || length > _capacity - offset || length == 0 ||
                offset % pageSize != 0 || length % pageSize != 0)
            {
                throw std::invalid_argument("The virtual memory operation must cover whole pages within the reserved range.");
            }
        }
    };
}
