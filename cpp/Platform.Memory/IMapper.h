#pragma once

#include "FileMapping.h"

namespace Platform::Memory
{
    // One mapper can serve several live views. File handles remain caller-owned.
    // Flush, Unmap and TryRemap receive only views originally returned by this mapper.
    class IMapper
    {
    public:
        virtual FileMapping Map(NativeFileHandle file, std::size_t capacity, FileAccess access,
            void* preferredAddress = nullptr) = 0;
        virtual void Unmap(FileMapping& view) noexcept { view = {}; }
        virtual void Flush(const FileMapping& view) = 0;
        virtual void Flush(const FileMapping& view, std::size_t offset, std::size_t length)
        {
            if (FileMapping::HasFlushRange(view, offset, length)) Flush(view);
        }
        // Optional fast path; false leaves the original view unchanged.
        virtual bool TryRemap(FileMapping&, std::size_t) { return false; }
        virtual ~IMapper() = default;
    };
}
