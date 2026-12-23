#pragma once

#include <cstddef>

#include "FileMappedResizableDirectMemory.h"

namespace Platform::Memory
{
    // A file-mapped memory backed by a new temporary file that is deleted with the memory. TBase is
    // the optional list of interfaces to implement, as in BasicFileMappedResizableDirectMemory.
    // ObjectName() reports "Temporary file stored memory block at '<path>' path.", like C#.
    template <typename TMapper, typename... TBase>
    class TemporaryFileMappedResizableDirectMemoryWithMapper final : public FileMappedResizableDirectMemoryWithMapper<TMapper, TBase...>
    {
        using base = FileMappedResizableDirectMemoryWithMapper<TMapper, TBase...>;

        public: explicit TemporaryFileMappedResizableDirectMemoryWithMapper(std::size_t minimumReservedCapacity)
            : base(minimumReservedCapacity)
        {
        }

        public: TemporaryFileMappedResizableDirectMemoryWithMapper(std::size_t minimumReservedCapacity,
            std::shared_ptr<TMapper> mapper, FileMappedMemoryLog logger = {})
            : base(minimumReservedCapacity, std::move(mapper), std::move(logger)) {}

        public: TemporaryFileMappedResizableDirectMemoryWithMapper()
            : TemporaryFileMappedResizableDirectMemoryWithMapper(base::MinimumCapacity) { }
    };

    template <typename... TBase>
    using BasicTemporaryFileMappedResizableDirectMemory = TemporaryFileMappedResizableDirectMemoryWithMapper<IMapper, TBase...>;

    using TemporaryFileMappedResizableDirectMemory = BasicTemporaryFileMappedResizableDirectMemory<>;
}
