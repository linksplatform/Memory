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
        mutable std::fstream _file;
        std::filesystem::path _path;
        mutable std::mutex _mutex;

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

        static std::fstream Open(const std::filesystem::path& path)
        {
            constexpr auto mode = std::ios::in | std::ios::out | std::ios::binary;
            std::fstream file(path, mode);
            if (!file.is_open())
            {
                // Append mode creates a missing file and preserves any contents if it already exists.
                std::ofstream(path, std::ios::app | std::ios::binary).close();
                file.open(path, mode);
            }
            return file;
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
            _file.clear();
            if (!_file.seekg(ByteOffset(index), std::ios::beg).read(reinterpret_cast<char*>(bytes.data()), sizeof(TElement)))
            {
                FileFailure("Cannot read file array element: ");
            }
            return std::bit_cast<TElement>(bytes);
        }

        void Write(std::size_t index, const TElement& value)
        {
            std::lock_guard lock(_mutex);
            _file.clear();
            if (!_file.seekp(ByteOffset(index), std::ios::beg)
                     .write(reinterpret_cast<const char*>(std::addressof(value)), sizeof(TElement))
                     .flush())
            {
                FileFailure("Cannot write file array element: ");
            }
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

        explicit FileArrayMemory(const std::filesystem::path& path) : FileArrayMemory(Open(path), path) {}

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
            _file.clear();
            _file.seekg(0, std::ios::end);
            const std::streamoff bytes = _file.tellg();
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

        // A shared instance serializes stream positioning and file extension.
        void Read(std::size_t index, std::span<TElement> destination) const
        {
            std::lock_guard lock(_mutex);
            const auto length = SizeUnlocked() / sizeof(TElement);
            if (index > length || destination.size() > length - index)
                throw std::out_of_range("The read range exceeds the complete file elements.");
            if (destination.empty()) return;
            const auto offset = ByteOffset(index);
            _file.clear();
            if (!_file.seekg(offset, std::ios::beg)) FileFailure("Cannot seek file array: ");
            auto bytes = std::as_writable_bytes(destination);
            while (!bytes.empty())
            {
                const auto count = (std::min)(bytes.size(), static_cast<std::size_t>((std::numeric_limits<std::streamsize>::max)()));
                if (!_file.read(reinterpret_cast<char*>(bytes.data()), static_cast<std::streamsize>(count)))
                    FileFailure("Cannot read file array range: ");
                bytes = bytes.subspan(count);
            }
        }

        void Write(std::size_t index, std::span<const TElement> source)
        {
            constexpr auto maxBytes = static_cast<std::uintmax_t>((std::numeric_limits<std::streamoff>::max)());
            if (index > maxBytes / sizeof(TElement) || source.size() > maxBytes / sizeof(TElement) - index)
                throw std::out_of_range("The write range exceeds the stream offset range.");
            if (source.empty()) return;
            std::lock_guard lock(_mutex);
            _file.clear();
            if (!_file.seekp(ByteOffset(index), std::ios::beg)) FileFailure("Cannot seek file array: ");
            auto bytes = std::as_bytes(source);
            while (!bytes.empty())
            {
                const auto count = (std::min)(bytes.size(), static_cast<std::size_t>((std::numeric_limits<std::streamsize>::max)()));
                if (!_file.write(reinterpret_cast<const char*>(bytes.data()), static_cast<std::streamsize>(count)))
                    FileFailure("Cannot write file array range: ");
                bytes = bytes.subspan(count);
            }
            if (!_file.flush()) FileFailure("Cannot flush file array: ");
        }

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
