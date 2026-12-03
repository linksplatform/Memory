#pragma once

#include <cstddef>
#include <stdexcept>
#include <utility>

#include "IResizableDirectMemory.h"

#if defined(_WIN32)
    #include <windows.h>
#else
    #include <unistd.h>
#endif

namespace Platform::Memory
{
    namespace Internal
    {
        inline std::size_t page_size() noexcept
        {
            std::size_t page_size;
        #if defined(_WIN32)
            SYSTEM_INFO sSysInfo;
            GetSystemInfo(&sSysInfo);
            page_size = sSysInfo.dwPageSize;
        #elif defined(PAGESIZE)
            page_size = PAGESIZE;
        #else
            page_size = sysconf(_SC_PAGESIZE);
        #endif
            return page_size;
        }

        inline auto PageSize = page_size();
    }

    class ResizableDirectMemoryBase : public IResizableDirectMemory
    {
        protected: using IResizableDirectMemory::pointer_t;
        protected: using IResizableDirectMemory::capacity_t;

        public: inline static const std::size_t MinimumCapacity = Internal::PageSize;

        private: pointer_t _pointer = nullptr;
        private: capacity_t _reservedCapacity = 0;
        private: capacity_t _usedCapacity = 0;

        public: std::size_t Size() const override
        {
            return UsedCapacity();
        }

        public: pointer_t& Pointer() override
        {
            return _pointer;
        }

        public: const pointer_t& Pointer() const override
        {
            return _pointer;
        }

        public: capacity_t ReservedCapacity() const override
        {
            return _reservedCapacity;
        }

        public: void ReservedCapacity(capacity_t value) override
        {
            if (value < _usedCapacity)
            {
                throw std::invalid_argument("Reserved capacity cannot be less than used capacity.");
            }
            if (value != _reservedCapacity)
            {
                OnReservedCapacityChanged(_reservedCapacity, value);
                _reservedCapacity = value;
            }
        }

        public: capacity_t UsedCapacity() const override
        {
            return _usedCapacity;
        }

        public: void UsedCapacity(capacity_t value) override
        {
            if (value > _reservedCapacity)
            {
                throw std::invalid_argument("Used capacity cannot exceed reserved capacity.");
            }
            _usedCapacity = value;
        }

        // Exchanges the block and both capacities with another instance. Derived classes that own
        // their block use this to implement move construction and copy-and-swap assignment.
        protected: void Swap(ResizableDirectMemoryBase& other) noexcept
        {
            std::swap(_pointer, other._pointer);
            std::swap(_reservedCapacity, other._reservedCapacity);
            std::swap(_usedCapacity, other._usedCapacity);
        }

        protected: virtual void OnReservedCapacityChanged(capacity_t oldReservedCapacity, capacity_t newReservedCapacity) = 0;

        protected: virtual ~ResizableDirectMemoryBase() = default;
    };
}
