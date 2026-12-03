#pragma once

#include <cstddef>
#include <format>
#include <string>

#include "FileMappedResizableDirectMemory.h"

namespace Platform::Memory
{
    class TemporaryFileMappedResizableDirectMemory final : public FileMappedResizableDirectMemory
    {
        public: explicit TemporaryFileMappedResizableDirectMemory(std::size_t minimumReservedCapacity)
            : FileMappedResizableDirectMemory(minimumReservedCapacity)
        {
        }

        public: TemporaryFileMappedResizableDirectMemory()
            : TemporaryFileMappedResizableDirectMemory(MinimumCapacity) { }

        // Description used in error messages, like ObjectName in the C# class.
        public: std::string ObjectName() const override
        {
            return std::format("Temporary file stored memory block at '{}' path.", Path.string());
        }
    };
}
