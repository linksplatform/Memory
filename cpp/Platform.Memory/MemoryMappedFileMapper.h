#pragma once

#include <memory>
#include <mio/mmap.hpp>

#include "NativeMapper.h"

namespace Platform::Memory
{
    // The existing mio backend, with native range flushing. NativeMapper is also available
    // for native mappings and Linux's mremap growth path.
    template <typename... TBase>
    class BasicMemoryMappedFileMapper : public BasicNativeMapper<TBase...>
    {
    public:
        FileMapping Map(NativeFileHandle file, std::size_t capacity, FileAccess access,
            void* preferredAddress = nullptr)
        {
            FileMapping::ValidateAccess(access);
            FileMapping::ValidateCapacity(capacity);
#ifdef _WIN32
            // Preserve the requested-address recovery used when a Windows shrink fails.
            return BasicNativeMapper<TBase...>::Map(file, capacity, access, preferredAddress);
#else
            (void)preferredAddress;
            std::error_code error;
            if (access == FileAccess::Read)
            {
                auto view = std::make_shared<mio::mmap_source>();
                view->map(file, 0, capacity, error);
                if (error) throw std::system_error(error, "Could not map file");
                return {const_cast<char*>(view->data()), capacity, true, [view](void*) { view->unmap(); }};
            }
            auto view = std::make_shared<mio::mmap_sink>();
            view->map(file, 0, capacity, error);
            if (error) throw std::system_error(error, "Could not map file");
            return {view->data(), capacity, false, [view](void*) { view->unmap(); }};
#endif
        }
        // A mio view must be unmapped by mio, so it cannot use NativeMapper's remap.
        bool TryRemap(FileMapping&, std::size_t) { return false; }
    };

    using MemoryMappedFileMapper = BasicMemoryMappedFileMapper<IMapper>;
}
