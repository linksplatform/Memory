#pragma once

#include <cstddef>
#include <cstdio>
#include <filesystem>
#include <iostream>
#include <system_error>

#include "FileMappedResizableDirectMemory.h"

namespace Platform::Memory
{
    class TemporaryFileMappedResizableDirectMemory final : public ResizableDirectMemoryBase
    {
        using base_t = FileMappedResizableDirectMemory;
        base_t base;

        pointer_t& Pointer() override
        {
            return base.Pointer();
        }

        const pointer_t& Pointer() const override
        {
            return base.Pointer();
        }

        void OnReservedCapacityChanged(capacity_t oldReservedCapacity, capacity_t newReservedCapacity) override
        {
            base.OnReservedCapacityChanged(oldReservedCapacity, newReservedCapacity);
        }

        public: explicit TemporaryFileMappedResizableDirectMemory(std::size_t minimumReservedCapacity) : base((std::filesystem::current_path() / std::tmpnam(nullptr)).string(), minimumReservedCapacity){}

        public: TemporaryFileMappedResizableDirectMemory() : TemporaryFileMappedResizableDirectMemory(base_t::MinimumCapacity) { }

        public: ~TemporaryFileMappedResizableDirectMemory() final
        {
            try { base.Close(); }
            catch (...) { }
            std::cout << base.Path;
            std::error_code error;
            std::filesystem::remove(base.Path, error);
        }
    };
}
