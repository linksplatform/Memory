#pragma once

#include <cerrno>
#include <cstdint>
#include <system_error>

#include "IMapper.h"

#ifndef _WIN32
#include <sys/stat.h>
#endif

namespace Platform::Memory
{
    template <typename... TBase>
    class BasicNativeMapper : public TBase...
    {
        static std::function<void(void*)> Unmapper(std::size_t capacity)
        {
#ifdef _WIN32
            (void)capacity;
            return [](void* data) { ::UnmapViewOfFile(data); };
#else
            return [capacity](void* data) { ::munmap(data, capacity); };
#endif
        }
        [[noreturn]] static void Failure(const char* operation)
        {
#ifdef _WIN32
            throw std::system_error(static_cast<int>(::GetLastError()), std::system_category(), operation);
#else
            throw std::system_error(errno, std::generic_category(), operation);
#endif
        }
    public:
        FileMapping Map(NativeFileHandle file, std::size_t capacity, FileAccess access,
            void* preferredAddress = nullptr)
        {
            FileMapping::ValidateAccess(access);
            FileMapping::ValidateCapacity(capacity);
            auto unmap = Unmapper(capacity); // Allocate the deleter before acquiring the view.
#ifdef _WIN32
            const auto length = static_cast<std::uint64_t>(capacity);
            const bool readOnly = access == FileAccess::Read;
            HANDLE section = ::CreateFileMappingW(file, nullptr, readOnly ? PAGE_READONLY : PAGE_READWRITE,
                static_cast<DWORD>(length >> 32), static_cast<DWORD>(length), nullptr);
            if (!section) Failure("Could not create file mapping");
            void* data = ::MapViewOfFileEx(section, readOnly ? FILE_MAP_READ : FILE_MAP_WRITE, 0, 0, capacity, preferredAddress);
            if (!data && preferredAddress)
                data = ::MapViewOfFile(section, readOnly ? FILE_MAP_READ : FILE_MAP_WRITE, 0, 0, capacity);
            const auto error = ::GetLastError();
            ::CloseHandle(section);
            if (!data) throw std::system_error(static_cast<int>(error), std::system_category(), "Could not map file");
#else
            struct stat status{};
            if (::fstat(file, &status) != 0) Failure("Could not get mapped file size");
            if (capacity > static_cast<std::uintmax_t>(status.st_size))
                throw std::out_of_range("The view exceeds the file length.");
            void* data = ::mmap(preferredAddress, capacity,
                access == FileAccess::Read ? PROT_READ : PROT_READ | PROT_WRITE, MAP_SHARED, file, 0);
            if (data == MAP_FAILED) Failure("Could not map file");
#endif
            return {data, capacity, access == FileAccess::Read, std::move(unmap)};
        }

        void Unmap(FileMapping& view) noexcept { view = {}; }

        void Flush(const FileMapping& view) { Flush(view, 0, view.Capacity()); }
        void Flush(const FileMapping& view, std::size_t offset, std::size_t length)
        {
            if (!FileMapping::HasFlushRange(view, offset, length) || view.IsReadOnly()) return;
#ifdef _WIN32
            if (!::FlushViewOfFile(static_cast<std::byte*>(view.Data()) + offset, length)) Failure("Could not flush mapped view");
#else
            const auto pageSize = static_cast<std::size_t>(::sysconf(_SC_PAGESIZE));
            const auto remainder = offset % pageSize;
            if (::msync(static_cast<std::byte*>(view.Data()) + offset - remainder, length + remainder, MS_SYNC) != 0)
                Failure("Could not flush mapped view");
#endif
        }

        bool TryRemap(FileMapping& view, std::size_t capacity)
        {
#if defined(__linux__) && defined(MREMAP_MAYMOVE)
            FileMapping::ValidateCapacity(capacity);
            if (!view.Data() || view.IsReadOnly() || capacity <= view.Capacity()) return false;
            auto unmap = Unmapper(capacity);
            void* data = ::mremap(view.Data(), view.Capacity(), capacity, MREMAP_MAYMOVE);
            if (data == MAP_FAILED) return false;
            (void)view.Release();
            view = {data, capacity, false, std::move(unmap)};
            return true;
#else
            (void)view;
            (void)capacity;
            return false;
#endif
        }
    };

    using NativeMapper = BasicNativeMapper<IMapper>;
}
