#pragma once

#include <array>
#include <algorithm>
#include <bit>
#include <cstddef>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <limits>
#include <format>
#include <memory>
#include <mutex>
#include <span>
#include <stdexcept>
#include <string>
#include <type_traits>
#include <utility>
#include <vector>
#include <cstdio>
#include <fcntl.h>
#ifdef _WIN32
#include <io.h>
#include <share.h>
#include <random>
#include <sys/stat.h>
#else
#include <unistd.h>
#endif

#include "FileMappedMemoryLog.h"
#include "IArrayMemory.h"

namespace Platform::Memory
{
    template <typename ...> class FileArrayMemory;

    // The C# class is constrained with `where TElement : struct`. Elements are stored as raw bytes,
    // so in C++ TElement must be trivially copyable; other types select the undefined primary
    // template and fail to compile.
    //
    // TBase is the optional list of interfaces to implement (issue #75): FileArrayMemory<TElement>
    // derives from no interface and is used through the CArrayMemory concept, and
    // FileArrayMemory<TElement, IArrayMemory<TElement>> can also be used through an
    // IArrayMemory<TElement> reference.
    template <typename TElement, typename... TBase>
        requires std::is_trivially_copyable_v<TElement>
    class FileArrayMemory<TElement, TBase...> final : public TBase...
    {

        // Reading moves the stream position, so const reads need a mutable stream.
        // Preserve the supplied-stream API. For path-based arrays keep the actual descriptor
        // for resize and sync, even if the directory entry is renamed or replaced.
        mutable std::fstream _file;
        struct CloseFile { void operator()(std::FILE* file) const noexcept { std::fclose(file); } };
        std::unique_ptr<std::FILE, CloseFile> _native;
        std::filesystem::path _path;
        mutable std::mutex _mutex;
        FileMappedMemoryLog _logger;

        void Log(std::string_view operation, std::size_t offset, std::size_t length) const noexcept
        {
            if (_logger)
            {
                try { _logger({FileMappedMemoryLogLevel::Trace, operation, _path, offset, length}); }
                catch (...) { }
            }
        }

        class Index
        {
            FileArrayMemory& _memory;
            std::size_t _index;

        public:
            Index(FileArrayMemory& memory, std::size_t index) noexcept : _memory(memory), _index(index) {}
            Index(const Index&) = default;

            operator TElement() const
            {
                return _memory.Read(_index);
            }

            Index& operator=(TElement value)
            {
                _memory.Write(_index, value);
                return *this;
            }

            Index& operator=(const Index& other)
            {
                return *this = static_cast<TElement>(other);
            }
        };

        static std::FILE* Open(const std::filesystem::path& path, [[maybe_unused]] int extraFlags = 0)
        {
#ifdef _WIN32
            int fd = -1;
            if (_wsopen_s(&fd, path.c_str(), _O_BINARY | _O_RDWR | _O_CREAT | _O_NOINHERIT | extraFlags,
                          _SH_DENYNO, _S_IREAD | _S_IWRITE) != 0) return nullptr;
            auto* file = _fdopen(fd, "r+b");
            if (!file) _close(fd);
#else
            const int fd = ::open(path.c_str(), O_RDWR | O_CREAT | O_CLOEXEC, 0666);
            if (fd < 0) return nullptr;
            auto* file = ::fdopen(fd, "r+b");
            if (!file) ::close(fd);
#endif
            return file;
        }

        void Seek(std::streamoff offset, int origin) const
        {
#ifdef _WIN32
            const auto result = _fseeki64(_native.get(), offset, origin);
#else
            const auto result = ::fseeko(_native.get(), offset, origin);
#endif
            if (result != 0) FileFailure("Cannot seek file array: ");
        }

        static std::streamoff ByteOffset(std::size_t index)
        {
            constexpr auto maxBytes = static_cast<std::uintmax_t>((std::numeric_limits<std::streamoff>::max)());
            if (index >= maxBytes / sizeof(TElement))
            {
                throw std::out_of_range("File array element is outside the stream offset range.");
            }
            return static_cast<std::streamoff>(static_cast<std::uintmax_t>(index) * sizeof(TElement));
        }

        [[noreturn]] void FileFailure(const char* operation) const
        {
            throw std::ios_base::failure(std::string(operation) + ObjectName());
        }

        TElement Read(std::size_t index) const
        {
            std::lock_guard lock(_mutex);
            if (index >= SizeUnlocked() / sizeof(TElement))
            {
                throw std::out_of_range("File array index must be less than Length().");
            }
            std::array<std::byte, sizeof(TElement)> bytes;
            ReadBytes(ByteOffset(index), bytes);
            return std::bit_cast<TElement>(bytes);
        }

        void Write(std::size_t index, const TElement& value)
        {
            Write(index, std::span<const TElement>{std::addressof(value), 1});
        }

        FileArrayMemory(std::FILE* file, const std::filesystem::path& path) : _native(file), _path(path)
        {
            if (!_native) FileFailure("Cannot open file array: ");
            if (std::setvbuf(_native.get(), nullptr, _IONBF, 0) != 0) FileFailure("Cannot configure file array: ");
        }

        int Descriptor() const
        {
            if (!_native) throw std::logic_error("Sync and SetLength require a path or temporary file array.");
#ifdef _WIN32
            return _fileno(_native.get());
#else
            return ::fileno(_native.get());
#endif
        }

    public:
        FileArrayMemory(std::fstream&& file, std::filesystem::path path)
            : _file(std::move(file)), _path(std::move(path))
        {
            if (!_file.is_open())
            {
                FileFailure("Cannot open file array: ");
            }
        }

        explicit FileArrayMemory(const std::filesystem::path& path, FileMappedMemoryLog logger = {})
            : FileArrayMemory(Open(path), path) { _logger = std::move(logger); }

        static FileArrayMemory Temporary()
        {
#ifdef _WIN32
            const auto directory = std::filesystem::temp_directory_path();
            std::random_device random;
            const auto path = directory / std::format("platform-memory-{}-{}.tmp", random(), random());
            auto* file = Open(path, _O_EXCL | _O_TEMPORARY);
#else
            auto* file = std::tmpfile();
#endif
            return FileArrayMemory(file, {});
        }

        FileArrayMemory(const FileArrayMemory&) = delete;
        FileArrayMemory& operator=(const FileArrayMemory&) = delete;

        // Description used in error messages, like ObjectName in the C# class.
        std::string ObjectName() const
        {
            return std::format("File stored memory block at '{}' path.", _path.string());
        }

        // The file length in bytes, including a trailing incomplete element if there is one.
        std::size_t Size() const
        {
            std::lock_guard lock(_mutex);
            return SizeUnlocked();
        }

    private:
        std::size_t SizeUnlocked() const
        {
            std::streamoff bytes;
            if (_native)
            {
                Seek(0, SEEK_END);
#ifdef _WIN32
                bytes = _ftelli64(_native.get());
#else
                bytes = ::ftello(_native.get());
#endif
            }
            else
            {
                _file.clear();
                _file.seekg(0, std::ios::end);
                bytes = _file.tellg();
            }
            if (bytes < 0)
            {
                FileFailure("Cannot determine file array size: ");
            }
            if (static_cast<std::uintmax_t>(bytes) > (std::numeric_limits<std::size_t>::max)())
            {
                throw std::overflow_error("File array is larger than can be represented by std::size_t.");
            }
            return static_cast<std::size_t>(bytes);
        }

    public:
        // The number of complete elements stored in the file.
        std::size_t Length() const
        {
            return Size() / sizeof(TElement);
        }

        std::size_t size() const { return Size(); }

        std::size_t length() const { return Length(); }

        // Throws std::out_of_range when index >= Length().
        TElement Get(std::size_t index) const
        {
            return Read(index);
        }

        // Writing at or past Length() extends the file, as in the C# FileArrayMemory.
        void Set(std::size_t index, TElement value)
        {
            Write(index, value);
        }

        // Select the slot and write it under one lock, including a partial final slot.
        std::size_t Push(TElement value)
        {
            std::lock_guard lock(_mutex);
            const auto index = SizeUnlocked() / sizeof(TElement);
            WriteBytes(ByteOffset(index), std::as_bytes(std::span{std::addressof(value), 1}));
            Log("append", index * sizeof(TElement), sizeof(TElement));
            return index;
        }

        void SetLength(std::size_t length)
        {
            std::lock_guard lock(_mutex);
            if (length > (std::numeric_limits<std::size_t>::max)() / sizeof(TElement))
                throw std::out_of_range("File length exceeds the addressable byte range.");
            const auto bytes = length == 0 ? 0 : ByteOffset(length - 1) + static_cast<std::streamoff>(sizeof(TElement));
#ifdef _WIN32
            const auto result = _chsize_s(Descriptor(), bytes);
#else
            const auto result = ::ftruncate(Descriptor(), bytes);
#endif
            if (result != 0) FileFailure("Cannot resize file array: ");
            Log("set-length", 0, static_cast<std::size_t>(bytes));
        }

        void Sync()
        {
            std::lock_guard lock(_mutex);
#ifdef _WIN32
            const auto result = _commit(Descriptor());
#else
            const auto result = ::fsync(Descriptor());
#endif
            if (result != 0) FileFailure("Cannot sync file array: ");
            Log("sync", 0, 0);
        }

        std::vector<TElement> ToArray() const
        {
            std::lock_guard lock(_mutex);
            const auto length = SizeUnlocked() / sizeof(TElement);
            std::vector<TElement> values;
            if constexpr (std::is_default_constructible_v<TElement> && !std::is_same_v<TElement, bool>)
            {
                values.resize(length);
                if (!values.empty()) ReadBytes(0, std::as_writable_bytes(std::span{values}));
            }
            else
            {
                values.reserve(length);
                std::array<std::byte, sizeof(TElement)> bytes;
                for (std::size_t i = 0; i < length; ++i)
                {
                    ReadBytes(ByteOffset(i), bytes);
                    values.push_back(std::bit_cast<TElement>(bytes));
                }
            }
            return values;
        }

        // A shared instance serializes stream positioning and file extension.
        void Read(std::size_t index, std::span<TElement> destination) const
        {
            std::lock_guard lock(_mutex);
            const auto length = SizeUnlocked() / sizeof(TElement);
            if (index > length || destination.size() > length - index)
                throw std::out_of_range("The read range exceeds the complete file elements.");
            if (destination.empty()) return;
            ReadBytes(ByteOffset(index), std::as_writable_bytes(destination));
        }

    private:
        void ReadBytes(std::streamoff offset, std::span<std::byte> bytes) const
        {
            if (_native)
            {
                Seek(offset, SEEK_SET);
                if (std::fread(bytes.data(), 1, bytes.size(), _native.get()) != bytes.size())
                    FileFailure("Cannot read file array range: ");
                return;
            }
            _file.clear();
            if (!_file.seekg(offset, std::ios::beg)) FileFailure("Cannot seek file array: ");
            while (!bytes.empty())
            {
                const auto count = (std::min)(bytes.size(), static_cast<std::size_t>((std::numeric_limits<std::streamsize>::max)()));
                if (!_file.read(reinterpret_cast<char*>(bytes.data()), static_cast<std::streamsize>(count)))
                    FileFailure("Cannot read file array range: ");
                bytes = bytes.subspan(count);
            }
        }

    public:
        void Write(std::size_t index, std::span<const TElement> source)
        {
            constexpr auto maxBytes = static_cast<std::uintmax_t>((std::numeric_limits<std::streamoff>::max)());
            if (index > maxBytes / sizeof(TElement) || source.size() > maxBytes / sizeof(TElement) - index)
                throw std::out_of_range("The write range exceeds the stream offset range.");
            if (source.empty()) return;
            std::lock_guard lock(_mutex);
            WriteBytes(ByteOffset(index), std::as_bytes(source));
        }

    private:
        void WriteBytes(std::streamoff offset, std::span<const std::byte> bytes)
        {
            if (_native)
            {
                Seek(offset, SEEK_SET);
                if (std::fwrite(bytes.data(), 1, bytes.size(), _native.get()) != bytes.size() ||
                    std::fflush(_native.get()) != 0) FileFailure("Cannot write file array range: ");
                return;
            }
            _file.clear();
            if (!_file.seekp(offset, std::ios::beg)) FileFailure("Cannot seek file array: ");
            while (!bytes.empty())
            {
                const auto count = (std::min)(bytes.size(), static_cast<std::size_t>((std::numeric_limits<std::streamsize>::max)()));
                if (!_file.write(reinterpret_cast<const char*>(bytes.data()), static_cast<std::streamsize>(count)))
                    FileFailure("Cannot write file array range: ");
                bytes = bytes.subspan(count);
            }
            if (!_file.flush()) FileFailure("Cannot flush file array: ");
        }

    public:
        Index operator[](std::size_t index) noexcept
        {
            return Index(*this, index);
        }

        // Reads the element; throws std::out_of_range when index >= Length().
        TElement operator[](std::size_t index) const
        {
            return Read(index);
        }
    };
}
