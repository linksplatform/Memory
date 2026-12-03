#pragma once

#include <algorithm>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <limits>
#include <locale>
#include <stdexcept>
#include <string>
#include <system_error>
#include <utility>

#include <gsl/gsl>
#include <mio/mmap.hpp>

#include "ResizableDirectMemoryBase.h"

namespace Platform::Memory
{
    class FileMappedResizableDirectMemory final : public ResizableDirectMemoryBase
    {
        using base = ResizableDirectMemoryBase;
        protected: using base::capacity_t;

        private: mio::mmap_sink _file;
        private: bool _open = false;

        public:
        FileMappedResizableDirectMemory(const FileMappedResizableDirectMemory&) = delete;
        FileMappedResizableDirectMemory& operator=(const FileMappedResizableDirectMemory&) = delete;

        FileMappedResizableDirectMemory(FileMappedResizableDirectMemory&& other)
            : base(std::move(other)), _file(std::move(other._file)),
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
            const auto size = std::filesystem::file_size(Path);
            const auto capacity = InitialReservedCapacity(size, minimumReservedCapacity);
            _open = true;
            ReservedCapacity(capacity);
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

        private: static capacity_t InitialReservedCapacity(std::uintmax_t fileSize, capacity_t minimumReservedCapacity)
        {
            const auto required = (std::max)({
                fileSize, std::uintmax_t{minimumReservedCapacity}, std::uintmax_t{MinimumCapacity}
            });
            const auto remainder = required % MinimumCapacity;
            const auto padding = remainder == 0 ? 0 : MinimumCapacity - remainder;
            if (required > (std::numeric_limits<capacity_t>::max)() - padding)
            {
                throw std::length_error("Mapped file exceeds the maximum reserved capacity");
            }
            return static_cast<capacity_t>(required + padding);
        }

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

        public: ~FileMappedResizableDirectMemory() final
        {
            try { Close(); }
            catch (...) { }
        }
    };
}
