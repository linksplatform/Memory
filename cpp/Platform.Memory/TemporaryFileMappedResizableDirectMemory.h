#pragma once

#include <cstddef>

#include "FileMappedResizableDirectMemory.h"

namespace Platform::Memory
{
    // A file-mapped memory backed by a new temporary file that is deleted with the memory. TBase is
    // the optional list of interfaces to implement, as in BasicFileMappedResizableDirectMemory.
    // ObjectName() reports "Temporary file stored memory block at '<path>' path.", like C#.
    template <typename... TBase>
    class BasicTemporaryFileMappedResizableDirectMemory final : public BasicFileMappedResizableDirectMemory<TBase...>
    {
        using base = BasicFileMappedResizableDirectMemory<TBase...>;

        public: explicit BasicTemporaryFileMappedResizableDirectMemory(std::size_t minimumReservedCapacity)
            : base(minimumReservedCapacity)
        {
        }

        public: BasicTemporaryFileMappedResizableDirectMemory(std::size_t minimumReservedCapacity,
            std::shared_ptr<IMapper> mapper, FileMappedMemoryLog logger = {})
            : base(minimumReservedCapacity, std::move(mapper), std::move(logger)) {}

        public: BasicTemporaryFileMappedResizableDirectMemory()
            : BasicTemporaryFileMappedResizableDirectMemory(base::MinimumCapacity) { }
    };

    using TemporaryFileMappedResizableDirectMemory = BasicTemporaryFileMappedResizableDirectMemory<>;
}
