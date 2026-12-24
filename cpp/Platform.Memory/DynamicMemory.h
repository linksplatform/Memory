#pragma once

#include <algorithm>
#include <array>
#include <cstdio>
#include <filesystem>
#include <memory>
#include <span>
#include <utility>
#include "NativeVirtualMemoryReservation.h"
#include "WindowsSparseFile.h"
#ifdef _WIN32
#include <io.h>
#include <share.h>
#include <sys/stat.h>
#include <fcntl.h>
#else
#include <fcntl.h>
#endif

namespace Platform::Memory
{
    // One synchronous access at a time. Pointers and references expire on return.
    // The caller coordinates threads, destruction and exclusive use of the backing file.
    class DynamicMemory final
    {
        const std::size_t _page = Internal::page_size();
        std::size_t _capacity;
        NativeVirtualMemoryReservation _region;
        std::unique_ptr<std::FILE, int (*)(std::FILE*)> _file{nullptr, &std::fclose};
        bool _active = false;

        std::size_t RoundUp(std::size_t value) const
        {
            if (value > static_cast<std::size_t>((std::numeric_limits<std::ptrdiff_t>::max)()) - (_page - 1))
                throw std::length_error("Capacity exceeds the supported address range.");
            return (value + _page - 1) / _page * _page;
        }

        static std::size_t Used(std::span<const std::byte> bytes)
        {
            while (!bytes.empty() && bytes.back() == std::byte{}) bytes = bytes.first(bytes.size() - 1);
            return bytes.size();
        }

        [[noreturn]] static void Failure()
        {
            throw std::system_error(errno, std::generic_category(), "Dynamic memory backing file");
        }

        void Seek(std::size_t offset, int origin = SEEK_SET)
        {
        #ifdef _WIN32
            if (_fseeki64(_file.get(), static_cast<__int64>(offset), origin) != 0) Failure();
        #else
            if (fseeko(_file.get(), static_cast<off_t>(offset), origin) != 0) Failure();
        #endif
        }

        std::size_t Size()
        {
            Seek(0, SEEK_END);
        #ifdef _WIN32
            const auto size = _ftelli64(_file.get());
        #else
            const auto size = ftello(_file.get());
        #endif
            if (size < 0) Failure();
            if (static_cast<std::uintmax_t>(size) > _capacity)
                throw std::length_error("File exceeds the virtual range.");
            return static_cast<std::size_t>(size);
        }

        void Read(std::size_t offset, std::span<std::byte> bytes)
        {
            Seek(offset);
            if (std::fread(bytes.data(), 1, bytes.size(), _file.get()) != bytes.size()) Failure();
        }

        std::size_t FindEnd(std::size_t end)
        {
            std::array<std::byte, 4096> buffer{};
            while (end > 0)
            {
                auto chunk = std::span{buffer}.first((std::min)(end, buffer.size()));
                end -= chunk.size();
                Read(end, chunk);
                if (auto used = Used(chunk)) return end + used;
            }
            return 0;
        }

        void Save(std::size_t offset, std::span<const std::byte> bytes, std::size_t size, std::size_t previous)
        {
            const auto used = Used(bytes);
            // Leave sparse gaps untouched. An imported file may already have a zero suffix.
            if (!previous && !used) return;
            const bool trim = used < previous &&
                (offset + bytes.size() >= size || FindEnd(size) <= offset + bytes.size());
            const auto count = trim ? used : (std::max)(previous, used);
            if (count > 0)
            {
                Seek(offset);
                if (std::fwrite(bytes.data(), 1, count, _file.get()) != count || std::fflush(_file.get()) != 0)
                    Failure();
            }
            if (trim)
            {
                const auto end = used == 0 ? FindEnd(offset) : offset + used;
            #ifdef _WIN32
                if (_chsize_s(_fileno(_file.get()), static_cast<__int64>(end)) != 0) Failure();
            #else
                if (ftruncate(fileno(_file.get()), static_cast<off_t>(end)) != 0) Failure();
            #endif
            }
        }

        void Release(std::size_t first, std::size_t end)
        {
            if (_file)
            {
                _region.Decommit(first, end - first);
                return;
            }
            for (auto page = first; page < end; page += _page)
                if (Used({_region.Address() + page, _page}) == 0) _region.Decommit(page, _page);
        }

    public:
        explicit DynamicMemory(std::size_t capacity) : _capacity(capacity), _region(RoundUp(capacity)) {}

        DynamicMemory(std::size_t capacity, const std::filesystem::path& path) : DynamicMemory(capacity)
        {
        #ifdef _WIN32
            int fd = -1;
            if (_wsopen_s(&fd, path.c_str(), _O_RDWR | _O_CREAT | _O_BINARY | _O_NOINHERIT,
                          _SH_DENYWR, _S_IREAD | _S_IWRITE) != 0) Failure();
            WindowsSparseFile::TryEnable(reinterpret_cast<HANDLE>(_get_osfhandle(fd)));
            _file.reset(_fdopen(fd, "r+b"));
            if (!_file) { _close(fd); Failure(); }
        #else
            const int fd = open(path.c_str(), O_RDWR | O_CREAT | O_CLOEXEC, 0600);
            if (fd < 0) Failure();
            _file.reset(fdopen(fd, "r+b"));
            if (!_file) { close(fd); Failure(); }
        #endif
            if (std::setvbuf(_file.get(), nullptr, _IONBF, 0) != 0) Failure();
            Size();
        }

        DynamicMemory(const DynamicMemory&) = delete;
        DynamicMemory& operator=(const DynamicMemory&) = delete;

        std::size_t Capacity() const noexcept { return _capacity; }

        template<typename Action>
        void Access(std::size_t offset, std::size_t length, Action&& action)
        {
            if (offset > _capacity || length > _capacity - offset)
                throw std::out_of_range("The requested byte range exceeds the region.");
            if (_active) throw std::logic_error("Nested access is unsafe.");
            struct Reset { bool& active; ~Reset() { active = false; } } reset{_active};
            _active = true;
            if (length == 0)
            {
                action(std::span<std::byte>{});
                return;
            }
            const auto first = offset / _page * _page;
            const auto end = RoundUp(offset + length);
            _region.Commit(first, end - first);
            std::span bytes{_region.Address() + offset, length};
            try
            {
                if (_file)
                {
                    const auto size = Size();
                    const auto count = offset < size ? (std::min)(size - offset, length) : 0;
                    if (count) Read(offset, bytes.first(count));
                    std::ranges::fill(bytes.subspan(count), std::byte{});
                    const auto previous = Used(bytes.first(count));
                    action(std::span{bytes});
                    Save(offset, bytes, size, previous);
                }
                else action(std::span{bytes});
            }
            catch (...)
            {
                Release(first, end);
                throw;
            }
            Release(first, end);
        }
    };
}
