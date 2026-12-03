#pragma once

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <exception>
#include <filesystem>
#include <format>
#include <limits>
#include <locale>
#include <memory>
#include <stdexcept>
#include <string>
#include <system_error>
#include <utility>

#include <gsl/gsl>
#include <mio/mmap.hpp>

#include "ResizableDirectMemoryBase.h"

#ifdef _WIN32
#include <random>
#include <windows.h>
#else
#include <cerrno>
#include <cstdlib>
#include <fcntl.h>
#include <sys/stat.h>
#include <unistd.h>
#endif

namespace Platform::Memory
{
    // Resizable direct memory stored in a memory-mapped file. TBase is the optional list of
    // interfaces to implement (issue #75): FileMappedResizableDirectMemory derives from no
    // interface and is used through the CResizableDirectMemory concept, and
    // BasicFileMappedResizableDirectMemory<IResizableDirectMemory> can also be used through an
    // IResizableDirectMemory reference.
    template <typename... TBase>
    class BasicFileMappedResizableDirectMemory
        : public ResizableDirectMemoryBase<BasicFileMappedResizableDirectMemory<TBase...>, TBase...>
    {
        using base = ResizableDirectMemoryBase<BasicFileMappedResizableDirectMemory<TBase...>, TBase...>;
        friend base;
        protected: using typename base::capacity_t;

        public: using base::MinimumCapacity;
        public: using base::Pointer;
        public: using base::ReservedCapacity;
        public: using base::UsedCapacity;

        public: std::filesystem::path Path;

        private:
#ifdef _WIN32
        using file_handle_t = HANDLE;
        using file_offset_t = LONGLONG;
        inline static const file_handle_t InvalidHandle = INVALID_HANDLE_VALUE;

        struct CloseSection
        {
            void operator()(HANDLE handle) const noexcept { ::CloseHandle(handle); }
        };

        struct UnmapView
        {
            void operator()(void* data) const noexcept { ::UnmapViewOfFile(data); }
        };
        struct mapping_t
        {
            std::unique_ptr<void, UnmapView> View;
            capacity_t Capacity = 0;
        };
#else
        using file_handle_t = int;
        using file_offset_t = off_t;
        static constexpr file_handle_t InvalidHandle = -1;
        using mapping_t = mio::mmap_sink;
#endif

        static constexpr auto MaxReservedCapacity = (std::min)({
            std::uintmax_t{(std::numeric_limits<capacity_t>::max)()},
            std::uintmax_t{(std::numeric_limits<file_offset_t>::max)()},
            std::uintmax_t{(std::numeric_limits<std::ptrdiff_t>::max)()}
        });

        struct FileHandle
        {
            file_handle_t Value = InvalidHandle;

            FileHandle() = default;
            FileHandle(FileHandle&& other) noexcept : Value(std::exchange(other.Value, InvalidHandle)) { }

            void Close() noexcept
            {
                if (Value != InvalidHandle)
                {
#ifdef _WIN32
                    ::CloseHandle(Value);
#else
                    ::close(Value);
#endif
                    Value = InvalidHandle;
                }
            }

            ~FileHandle() { Close(); }
        };

        class TemporaryFile
        {
            std::filesystem::path::string_type _name;

        public:
            explicit TemporaryFile(FileHandle& file)
            {
                const auto directory = std::filesystem::absolute(std::filesystem::temp_directory_path());
#ifdef _WIN32
                std::random_device random;
                for (int attempt = 0; attempt < 32; ++attempt)
                {
                    _name = (directory / (L"lpm-" + std::to_wstring(random()) + L".tmp")).native();
                    file.Value = ::CreateFileW(_name.c_str(), GENERIC_READ | GENERIC_WRITE,
                        FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, nullptr);
                    if (file.Value != InvalidHandle)
                    {
                        return;
                    }
                    const auto error = ::GetLastError();
                    if (error != ERROR_FILE_EXISTS && error != ERROR_ALREADY_EXISTS)
                    {
                        throw std::filesystem::filesystem_error("Could not create temporary file", _name,
                            {static_cast<int>(error), std::system_category()});
                    }
                }
                throw std::filesystem::filesystem_error("Could not create a unique temporary file", directory,
                    {ERROR_FILE_EXISTS, std::system_category()});
#else
                _name = (directory / "lpm-XXXXXX").native();
                file.Value = ::mkstemp(_name.data());
                if (file.Value == InvalidHandle)
                {
                    const auto error = errno;
                    throw std::filesystem::filesystem_error("Could not create temporary file", directory,
                        {error, std::generic_category()});
                }
#endif
            }

            TemporaryFile(const TemporaryFile&) = delete;
            TemporaryFile& operator=(const TemporaryFile&) = delete;

            const std::filesystem::path::value_type* Name() const noexcept { return _name.c_str(); }

            ~TemporaryFile()
            {
#ifdef _WIN32
                ::DeleteFileW(Name());
#else
                ::unlink(Name());
#endif
            }
        };

        // Release the mapping and file handle before deleting the temporary file.
        std::unique_ptr<TemporaryFile> _temporaryFile;

        // Set only by the constructor used by TemporaryFileMappedResizableDirectMemory, so
        // ObjectName() describes the object's type without a virtual call. A memory move-constructed
        // from a temporary one is a plain file-mapped memory, as in C#.
        bool _isTemporary = false;
        FileHandle _file;
        mapping_t _mapping;

        public:
        BasicFileMappedResizableDirectMemory(const BasicFileMappedResizableDirectMemory&) = delete;
        BasicFileMappedResizableDirectMemory& operator=(const BasicFileMappedResizableDirectMemory&) = delete;

        BasicFileMappedResizableDirectMemory(BasicFileMappedResizableDirectMemory&& other)
            : base(std::move(other)), Path(std::move(other.Path)), _temporaryFile(std::move(other._temporaryFile)),
              _file(std::move(other._file)), _mapping(std::move(other._mapping))
        {
            other.Pointer() = nullptr;
        }

        public: BasicFileMappedResizableDirectMemory(const std::string& path, capacity_t minimumReservedCapacity) : Path(path)
        {
            const std::locale locale;
            const auto& ctype = std::use_facet<std::ctype<wchar_t>>(locale);
            Expects(std::ranges::any_of(path, [&ctype](char c) { return !ctype.is(std::ctype_base::space, c); }));
            OpenFile();
            InitializeCapacity(minimumReservedCapacity);
        }

        protected: explicit BasicFileMappedResizableDirectMemory(capacity_t minimumReservedCapacity)
        {
            _isTemporary = true;
            _temporaryFile = std::make_unique<TemporaryFile>(_file);
            Path = _temporaryFile->Name();
#ifndef _WIN32
            if (::fcntl(_file.Value, F_SETFD, FD_CLOEXEC) == -1)
            {
                ThrowFileError("Could not set close-on-exec on temporary file");
            }
#endif
            InitializeCapacity(minimumReservedCapacity);
        }

        private: void InitializeCapacity(capacity_t minimumReservedCapacity)
        {
            const auto size = FileSize();
            ReservedCapacity(InitialReservedCapacity(size, minimumReservedCapacity));
            UsedCapacity(static_cast<capacity_t>(size));
        }

        public: explicit BasicFileMappedResizableDirectMemory(const std::string& path) : BasicFileMappedResizableDirectMemory(path, MinimumCapacity) { }

        // Description used in error messages, like ObjectName in the C# class.
        public: std::string ObjectName() const
        {
            if (_isTemporary)
            {
                return std::format("Temporary file stored memory block at '{}' path.", Path.string());
            }
            return std::format("File stored memory block at '{}' path.", Path.string());
        }

        // Public as before #75: callers may remap to a new reservation directly, as the
        // mapped-file interoperability fixture does to check failed truncation on Windows.
        public: void OnReservedCapacityChanged(capacity_t, capacity_t newReservedCapacity)
        {
            if (_file.Value == InvalidHandle)
            {
                throw std::logic_error("Cannot resize a closed mapped file: " + ObjectName());
            }
            if (newReservedCapacity > MaxReservedCapacity)
            {
                throw std::length_error("Mapped file exceeds the maximum reserved capacity: " + ObjectName());
            }
            const auto oldFileSize = FileSize();
#ifdef _WIN32
            // CreateFileMapping can extend a live file. Truncation requires
            // releasing every view first.
            if (newReservedCapacity < oldFileSize)
            {
                const auto oldAddress = _mapping.View.get();
                const auto oldCapacity = _mapping.Capacity;
                SetMapping({});
                try
                {
                    ResizeFile(newReservedCapacity);
                    SetMapping(MapFile(newReservedCapacity, oldAddress));
                }
                catch (...)
                {
                    RestoreMapping(oldCapacity, oldFileSize, oldAddress);
                    throw;
                }
                return;
            }
            SetMapping(MapFile(newReservedCapacity));
#else
            if (newReservedCapacity > oldFileSize)
            {
                ResizeFile(newReservedCapacity);
                try
                {
                    SetMapping(MapFile(newReservedCapacity));
                }
                catch (...)
                {
                    ResizeFile(oldFileSize);
                    throw;
                }
                return;
            }

            // Prepare the shorter view before truncating so a failed mmap
            // or truncate leaves the old view and its bytes intact.
            auto replacement = MapFile(newReservedCapacity);
            if (newReservedCapacity < oldFileSize)
            {
                ResizeFile(newReservedCapacity);
            }
            SetMapping(std::move(replacement));
#endif
        }

        private: static capacity_t InitialReservedCapacity(std::uintmax_t fileSize, capacity_t minimumReservedCapacity)
        {
            const auto pageSize = std::uintmax_t{MinimumCapacity};
            const auto required = (std::max)({fileSize, std::uintmax_t{minimumReservedCapacity}, pageSize});
            const auto remainder = required % pageSize;
            const auto padding = remainder == 0 ? 0 : pageSize - remainder;
            if (required > MaxReservedCapacity - padding)
            {
                throw std::length_error("Mapped file exceeds the maximum reserved capacity");
            }
            return static_cast<capacity_t>(required + padding);
        }

        private: [[noreturn]] void ThrowFileError(const char* operation) const
        {
#ifdef _WIN32
            const auto error = static_cast<int>(::GetLastError());
#else
            const auto error = errno;
#endif
            throw std::filesystem::filesystem_error(operation, Path, {error, std::system_category()});
        }

        private: void OpenFile()
        {
#ifdef _WIN32
            _file.Value = ::CreateFileW(Path.c_str(), GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
#else
            _file.Value = ::open(Path.c_str(), O_RDWR | O_CREAT | O_CLOEXEC, 0666);
#endif
            if (_file.Value == InvalidHandle)
            {
                ThrowFileError("Could not open mapped file");
            }
        }

        private: std::uintmax_t FileSize() const
        {
#ifdef _WIN32
            LARGE_INTEGER status;
            if (!::GetFileSizeEx(_file.Value, &status))
#else
            struct stat status;
            if (::fstat(_file.Value, &status) != 0)
#endif
            {
                ThrowFileError("Could not get mapped file size");
            }
#ifdef _WIN32
            return status.QuadPart;
#else
            return status.st_size;
#endif
        }

        private: void ResizeFile(std::uintmax_t capacity)
        {
#ifdef _WIN32
            FILE_END_OF_FILE_INFO endOfFile{};
            endOfFile.EndOfFile.QuadPart = static_cast<file_offset_t>(capacity);
            if (!::SetFileInformationByHandle(_file.Value, FileEndOfFileInfo, &endOfFile, sizeof(endOfFile)))
#else
            if (::ftruncate(_file.Value, static_cast<file_offset_t>(capacity)) != 0)
#endif
            {
                ThrowFileError("Could not resize mapped file");
            }
        }

#ifdef _WIN32
        private: void RestoreMapping(capacity_t oldCapacity, std::uintmax_t oldFileSize, void* oldAddress)
        {
            try
            {
                if (FileSize() != oldFileSize)
                {
                    ResizeFile(oldFileSize);
                }
                SetMapping(MapFile(oldCapacity, oldAddress));
            }
            catch (...)
            {
                std::throw_with_nested(std::runtime_error("Could not restore the previous mapped view"));
            }
        }

        private: mapping_t MapFile(capacity_t capacity, void* address = nullptr)
        {
            if (capacity == 0)
            {
                return {};
            }
            const auto length = static_cast<std::uint64_t>(capacity);
            std::unique_ptr<void, CloseSection> section(::CreateFileMappingW(_file.Value, nullptr, PAGE_READWRITE,
                static_cast<DWORD>(length >> 32), static_cast<DWORD>(length), nullptr));
            if (!section)
            {
                ThrowFileError("Could not create file mapping");
            }
            std::unique_ptr<void, UnmapView> view(::MapViewOfFileEx(section.get(), FILE_MAP_WRITE, 0, 0, capacity, address));
            if (!view && address)
            {
                view.reset(::MapViewOfFile(section.get(), FILE_MAP_WRITE, 0, 0, capacity));
            }
            if (!view)
            {
                ThrowFileError("Could not map file");
            }
            return {std::move(view), capacity};
        }
#else
        private: mapping_t MapFile(capacity_t capacity)
        {
            if (capacity == 0)
            {
                return {};
            }
            mapping_t view;
            std::error_code error;
            view.map(_file.Value, 0, capacity, error);
            if (error)
            {
                throw std::filesystem::filesystem_error("Could not map file", Path, error);
            }
            return view;
        }
#endif

        private: void SetMapping(mapping_t view)
        {
            _mapping = std::move(view);
#ifdef _WIN32
            Pointer() = _mapping.View.get();
#else
            Pointer() = _mapping.data();
#endif
        }

        public: void Close()
        {
            if (_file.Value == InvalidHandle)
            {
                return;
            }
#ifdef _WIN32
            if (_mapping.View && (!::FlushViewOfFile(_mapping.View.get(), 0) || !::FlushFileBuffers(_file.Value)))
            {
                ThrowFileError("Could not flush mapped file");
            }
#else
            if (_mapping.is_mapped())
            {
                std::error_code error;
                _mapping.sync(error);
                if (error)
                {
                    throw std::filesystem::filesystem_error("Could not flush mapped file", Path, error);
                }
            }
#endif
            SetMapping({});
            if (UsedCapacity() != FileSize())
            {
                ResizeFile(UsedCapacity());
            }
            _file.Close();
        }

        // Not virtual unless an interface in TBase declares a virtual destructor, so delete a
        // TemporaryFileMappedResizableDirectMemory through its own type or through such an interface.
        public: ~BasicFileMappedResizableDirectMemory()
        {
            try { Close(); }
            catch (...) { }
        }
    };

    using FileMappedResizableDirectMemory = BasicFileMappedResizableDirectMemory<>;
}
