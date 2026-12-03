#pragma once

#include <algorithm>
#include <array>
#include <cerrno>
#include <cstdint>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <limits>
#include <locale>
#include <memory>
#include <stdexcept>
#include <string>
#include <system_error>
#include <utility>

#if defined(_WIN32)
#include <windows.h>
#else
#include <unistd.h>
#endif

#include <gsl/gsl>
#include <mio/mmap.hpp>

#include "ResizableDirectMemoryBase.h"

namespace Platform::Memory
{
    class FileMappedResizableDirectMemory : public ResizableDirectMemoryBase
    {
        using base = ResizableDirectMemoryBase;
        protected: using base::capacity_t;

        private: class TemporaryFile
        {
        #if defined(_WIN32)
            std::array<wchar_t, MAX_PATH> _name{};
        #else
            std::string _name;
        #endif

        public:
            TemporaryFile()
            {
                const auto directory = std::filesystem::absolute(std::filesystem::temp_directory_path());
            #if defined(_WIN32)
                if (::GetTempFileNameW(directory.c_str(), L"lpm", 0, _name.data()) == 0)
                {
                    throw std::system_error(::GetLastError(), std::system_category(), "Could not create temporary file");
                }
            #else
                _name = (directory / "lpm-XXXXXX").native();
                const int descriptor = ::mkstemp(_name.data());
                if (descriptor == -1)
                {
                    throw std::system_error(errno, std::generic_category(), "Could not create temporary file");
                }
                ::close(descriptor);
            #endif
            }

            TemporaryFile(const TemporaryFile&) = delete;
            TemporaryFile& operator=(const TemporaryFile&) = delete;

            const std::filesystem::path::value_type* Name() const noexcept { return _name.data(); }

            ~TemporaryFile()
            {
            #if defined(_WIN32)
                ::DeleteFileW(Name());
            #else
                ::unlink(Name());
            #endif
            }
        };

        // Release the mapping before deleting its temporary file, even if Close fails.
        private: std::unique_ptr<TemporaryFile> _temporaryFile;
        private: mio::mmap_sink _file;
        private: bool _open = false;

        public:
        FileMappedResizableDirectMemory(const FileMappedResizableDirectMemory&) = delete;
        FileMappedResizableDirectMemory& operator=(const FileMappedResizableDirectMemory&) = delete;

        FileMappedResizableDirectMemory(FileMappedResizableDirectMemory&& other)
            : base(std::move(other)), _temporaryFile(std::move(other._temporaryFile)), _file(std::move(other._file)),
              _open(std::exchange(other._open, false)), Path(std::move(other.Path))
        {
            other.Pointer() = nullptr;
        }

        public: FileMappedResizableDirectMemory(const std::string& path, capacity_t minimumReservedCapacity) : Path(path)
        {
            const std::locale locale;
            const auto& ctype = std::use_facet<std::ctype<wchar_t>>(locale);
            Expects(std::ranges::any_of(path, [&ctype](char c) { return !ctype.is(std::ctype_base::space, c); }));
            if (!std::filesystem::exists(Path))
            {
                std::ofstream file{Path, std::ios::binary | std::ios::app};
            }
            Open(minimumReservedCapacity);
        }

        protected: explicit FileMappedResizableDirectMemory(capacity_t minimumReservedCapacity)
            : _temporaryFile(std::make_unique<TemporaryFile>()), Path(_temporaryFile->Name())
        {
            Open(minimumReservedCapacity);
        }

        private: void Open(capacity_t minimumReservedCapacity)
        {
            auto size = std::filesystem::file_size(Path);
            auto capacity = (std::max)(size, static_cast<std::uintmax_t>(minimumReservedCapacity));
            capacity = (std::max)(capacity, static_cast<std::uintmax_t>(MinimumCapacity));
            const auto remainder = capacity % MinimumCapacity;
            const auto padding = remainder == 0 ? 0 : MinimumCapacity - remainder;
            if (capacity > (std::numeric_limits<capacity_t>::max)() - padding)
            {
                throw std::length_error("Mapped file exceeds the maximum reserved capacity");
            }
            _open = true;
            ReservedCapacity(static_cast<capacity_t>(capacity + padding));
            UsedCapacity(static_cast<capacity_t>(size));
        }

        public: void OnReservedCapacityChanged(capacity_t oldReservedCapacity, capacity_t newReservedCapacity) final
        {
            if (!_open)
            {
                throw std::logic_error("Cannot resize a closed mapped file");
            }
            const auto oldFileSize = std::filesystem::file_size(Path);
            bool resized = false;
            UnmapFile();
            try
            {
                if (newReservedCapacity != oldFileSize)
                {
                    std::filesystem::resize_file(Path, newReservedCapacity);
                    resized = true;
                }
                MapFile(newReservedCapacity);
            }
            catch (...)
            {
                std::error_code error;
                if (resized)
                {
                    std::filesystem::resize_file(Path, oldFileSize, error);
                }
                if (!error)
                {
                    try { MapFile(oldReservedCapacity); }
                    catch (...) { }
                }
                throw;
            }
        }

        public: std::filesystem::path Path;
        public: explicit FileMappedResizableDirectMemory(const std::string& path) : FileMappedResizableDirectMemory(path, MinimumCapacity) { }

        private: void MapFile(capacity_t capacity)
        {
            if (capacity == 0)
            {
                return;
            }
            std::error_code error;
            _file.map(Path.native(), 0, capacity, error);
            if (error)
            {
                throw std::system_error(error, "Could not map file");
            }
            Pointer() = _file.data();
        }

        private: void UnmapFile()
        {
            _file.unmap();
            Pointer() = nullptr;
        }

        public: void Close()
        {
            if (!_open)
            {
                return;
            }
            if (_file.is_mapped())
            {
                std::error_code error;
                _file.sync(error);
                if (error)
                {
                    throw std::system_error(error, "Could not flush mapped file");
                }
            }
            UnmapFile();
            std::filesystem::resize_file(Path, UsedCapacity());
            _open = false;
        }

        public: ~FileMappedResizableDirectMemory() override
        {
            try { Close(); }
            catch (...) { }
        }
    };
}
