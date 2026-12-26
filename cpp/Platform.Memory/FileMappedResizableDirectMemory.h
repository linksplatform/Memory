#pragma once

#include <algorithm>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <chrono>
#include <condition_variable>
#include <future>
#include <mutex>
#include <span>
#include <stop_token>
#include <thread>
#include <vector>
#include <exception>
#include <filesystem>
#include <format>
#include <limits>
#include <locale>
#include <memory>
#include <stdexcept>
#include <string>
#include <system_error>
#include <type_traits>
#include <utility>

#include "MemoryMappedFileMapper.h"
#include "FileMappedMemoryLog.h"
#include "WindowsSparseFile.h"
#include "ResizableDirectMemoryExtensions.h"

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
    template <typename TMapper, typename... TBase>
    class FileMappedResizableDirectMemoryWithMapper
        : public ResizableDirectMemoryBase<FileMappedResizableDirectMemoryWithMapper<TMapper, TBase...>, TBase...>
    {
        using base = ResizableDirectMemoryBase<FileMappedResizableDirectMemoryWithMapper<TMapper, TBase...>, TBase...>;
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


#else
        using file_handle_t = int;
        using file_offset_t = off_t;
        static constexpr file_handle_t InvalidHandle = -1;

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
        FileMapping _mapping;
        std::shared_ptr<TMapper> _mapper;
        FileAccess _access = FileAccess::ReadWrite;
        FileMappedMemoryLog _logger;
        mutable std::mutex _operationMutex;
        std::mutex _workerMutex;
        std::jthread _periodic;
        std::atomic<bool> _periodicFinished = true;
        std::vector<std::shared_future<void>> _async;
        bool _closing = false;

        public: bool FlushOnDispose = true;

        private: void Log(FileMappedMemoryLogLevel level, std::string_view operation,
            std::size_t offset, std::size_t length) const noexcept
        {
            if (_logger)
            {
                try { _logger({level, operation, Path, offset, length}); }
                catch (...) { }
            }
        }

        private: void StopBackground()
        {
            std::jthread periodic;
            std::vector<std::shared_future<void>> pending;
            {
                std::lock_guard lock(_workerMutex);
                _closing = true;
                periodic = std::move(_periodic);
                pending.swap(_async);
            }
            if (periodic.joinable()) { periodic.request_stop(); periodic.join(); }
            for (auto& task : pending) task.wait();
        }

        private: static std::shared_ptr<TMapper> DefaultMapper()
        {
            if constexpr (std::is_same_v<TMapper, IMapper>) return std::make_shared<MemoryMappedFileMapper>();
            else return std::make_shared<TMapper>();
        }

        private: static FileMappedResizableDirectMemoryWithMapper& PrepareMove(FileMappedResizableDirectMemoryWithMapper& other)
        {
            other.StopBackground();
            return other;
        }

        public:
        FileMappedResizableDirectMemoryWithMapper(const FileMappedResizableDirectMemoryWithMapper&) = delete;
        FileMappedResizableDirectMemoryWithMapper& operator=(const FileMappedResizableDirectMemoryWithMapper&) = delete;

        FileMappedResizableDirectMemoryWithMapper(FileMappedResizableDirectMemoryWithMapper&& other)
            : base(std::move(PrepareMove(other))), Path(std::move(other.Path)), _temporaryFile(std::move(other._temporaryFile)),
              _file(std::move(other._file)), _mapping(std::move(other._mapping)), _mapper(std::move(other._mapper)),
              _access(other._access), _logger(std::move(other._logger)), FlushOnDispose(other.FlushOnDispose)
        {
            other.Pointer() = nullptr;
        }

        public: FileMappedResizableDirectMemoryWithMapper(const std::string& path, capacity_t minimumReservedCapacity)
            : FileMappedResizableDirectMemoryWithMapper(path, DefaultMapper(),
                FileAccess::ReadWrite, minimumReservedCapacity) {}

        public: FileMappedResizableDirectMemoryWithMapper(const std::string& path, FileAccess access,
            capacity_t minimumReservedCapacity = MinimumCapacity, FileMappedMemoryLog logger = {})
            : FileMappedResizableDirectMemoryWithMapper(path, DefaultMapper(),
                access, minimumReservedCapacity, std::move(logger)) {}

        public: FileMappedResizableDirectMemoryWithMapper(const std::string& path, std::shared_ptr<TMapper> mapper,
            FileAccess access = FileAccess::ReadWrite, capacity_t minimumReservedCapacity = MinimumCapacity,
            FileMappedMemoryLog logger = {})
            : Path(path), _mapper(std::move(mapper)), _access(access), _logger(std::move(logger))
        {
            if (!_mapper) throw std::invalid_argument("A mapper is required.");
            FileMapping::ValidateAccess(access);
            const std::locale locale;
            const auto& ctype = std::use_facet<std::ctype<wchar_t>>(locale);
            if (!std::ranges::any_of(path, [&ctype](char c) {
                return !ctype.is(std::ctype_base::space, c);
            }))
                throw std::invalid_argument("A mapped file path is required.");
            OpenFile();
            InitializeCapacity(minimumReservedCapacity);
        }

        protected: explicit FileMappedResizableDirectMemoryWithMapper(capacity_t minimumReservedCapacity,
            std::shared_ptr<TMapper> mapper = DefaultMapper(), FileMappedMemoryLog logger = {})
            : _mapper(std::move(mapper)), _logger(std::move(logger))
        {
            if (!_mapper) throw std::invalid_argument("A mapper is required.");
            FlushOnDispose = false;
            _isTemporary = true;
            _temporaryFile = std::make_unique<TemporaryFile>(_file);
            Path = _temporaryFile->Name();
#ifndef _WIN32
            if (::fcntl(_file.Value, F_SETFD, FD_CLOEXEC) == -1)
            {
                ThrowFileError("Could not set close-on-exec on temporary file");
            }
#else
            Log(FileMappedMemoryLogLevel::Trace, WindowsSparseFile::TryEnable(_file.Value) ? "sparse-enabled" : "sparse-unavailable", 0, 0);
#endif
            InitializeCapacity(minimumReservedCapacity);
        }

        private: void InitializeCapacity(capacity_t minimumReservedCapacity)
        {
            const auto size = FileSize();
            if (size > MaxReservedCapacity) throw CapacityOverflowException("Mapped file exceeds the maximum capacity.");
            if (_access == FileAccess::Read)
            {
                SetMapping(MapFile(static_cast<capacity_t>(size)));
                this->InitializeReadOnly(static_cast<capacity_t>(size));
            }
            else
            {
                this->Reserve(InitialReservedCapacity(size, minimumReservedCapacity));
                this->Resize(static_cast<capacity_t>(size));
            }
        }

        public: explicit FileMappedResizableDirectMemoryWithMapper(const std::string& path) : FileMappedResizableDirectMemoryWithMapper(path, MinimumCapacity) { }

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
        private: bool ReadOnlyMode() const { return _access == FileAccess::Read; }

        public: template <typename T> std::span<const T> AsReadOnlySpan() const
        { return Platform::Memory::AsReadOnlySpan<T>(*this); }
        public: template <typename T> std::span<const T> AsReadOnlySpan(std::size_t byteOffset, std::size_t length) const
        { return Platform::Memory::AsReadOnlySpan<T>(*this, byteOffset, length); }

        public: void OnReservedCapacityChanged(capacity_t oldCapacity, capacity_t newReservedCapacity)
        {
            std::lock_guard lock(_operationMutex);
            try
            {
                ResizeMapping(newReservedCapacity);
                Log(FileMappedMemoryLogLevel::Debug, "resize", oldCapacity, newReservedCapacity);
            }
            catch (...)
            {
                Log(FileMappedMemoryLogLevel::Warning, "resize-failed", oldCapacity, newReservedCapacity);
                throw;
            }
        }

        private: void ResizeMapping(capacity_t newReservedCapacity)
        {
            if (this->IsReadOnly()) throw std::logic_error("The memory is read-only.");
            if (_file.Value == InvalidHandle)
            {
                throw std::logic_error("Cannot resize a closed mapped file: " + ObjectName());
            }
            if (newReservedCapacity > MaxReservedCapacity)
            {
                throw CapacityOverflowException("Mapped file exceeds the maximum reserved capacity: " + ObjectName());
            }
            const auto oldFileSize = FileSize();
#ifdef _WIN32
            // CreateFileMapping can extend a live file. Truncation requires
            // releasing every view first.
            if (newReservedCapacity < oldFileSize)
            {
                const auto oldAddress = _mapping.Data();
                const auto oldCapacity = _mapping.Capacity();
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
            try { SetMapping(MapFile(newReservedCapacity)); }
            catch (...)
            {
                // A section can extend the file before MapViewOfFile fails. Windows
                // requires releasing the previous view before undoing that extension.
                if (FileSize() != oldFileSize)
                {
                    const auto oldAddress = _mapping.Data();
                    const auto oldCapacity = _mapping.Capacity();
                    SetMapping({});
                    RestoreMapping(oldCapacity, oldFileSize, oldAddress);
                }
                throw;
            }
#else
            if (newReservedCapacity > oldFileSize)
            {
                ResizeFile(newReservedCapacity);
                try
                {
                    if (_mapper->TryRemap(_mapping, newReservedCapacity)) Pointer() = _mapping.Data();
                    else SetMapping(MapFile(newReservedCapacity));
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
                throw CapacityOverflowException("Mapped file exceeds the maximum reserved capacity");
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
            _file.Value = ::CreateFileW(Path.c_str(), this->IsReadOnly() ? GENERIC_READ : GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, this->IsReadOnly() ? OPEN_EXISTING : OPEN_ALWAYS,
                FILE_ATTRIBUTE_NORMAL, nullptr);
            if (_file.Value != InvalidHandle && !this->IsReadOnly())
                Log(FileMappedMemoryLogLevel::Trace, WindowsSparseFile::TryEnable(_file.Value) ? "sparse-enabled" : "sparse-unavailable", 0, 0);
#else
            _file.Value = ::open(Path.c_str(), this->IsReadOnly() ? O_RDONLY | O_CLOEXEC : O_RDWR | O_CREAT | O_CLOEXEC, 0666);
            Log(FileMappedMemoryLogLevel::Trace, "sparse-filesystem-managed", 0, 0);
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
            Log(FileMappedMemoryLogLevel::Trace, "resize-file", 0, static_cast<std::size_t>(capacity));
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

#endif
        private: FileMapping MapFile(capacity_t capacity, void* address = nullptr)
        {
            if (capacity == 0) return {};
            auto view = _mapper->Map(_file.Value, capacity, _access, address);
            if (!view.Data() || view.Capacity() != capacity || view.IsReadOnly() != this->IsReadOnly())
                throw std::logic_error("The mapper returned an invalid view.");
            Log(FileMappedMemoryLogLevel::Trace, "map", 0, capacity);
            return view;
        }

        private: void SetMapping(FileMapping view)
        {
            if (_mapping.Data())
            {
                Log(FileMappedMemoryLogLevel::Trace, "unmap", 0, _mapping.Capacity());
                _mapper->Unmap(_mapping);
            }
            _mapping = std::move(view);
            Pointer() = _mapping.Data();
        }

        private: void FlushView(std::size_t offset, std::size_t length)
        {
            if (_file.Value == InvalidHandle) throw std::logic_error("The mapped file is closed.");
            if (offset > _mapping.Capacity() || length > _mapping.Capacity() - offset)
                throw std::out_of_range("The flush range exceeds the mapped view.");
            if (length == 0 || this->IsReadOnly()) return;
            _mapper->Flush(_mapping, offset, length);
            Log(FileMappedMemoryLogLevel::Trace, "flush", offset, length);
        }

        private: void SyncFile()
        {
#ifdef _WIN32
            if (!::FlushFileBuffers(_file.Value)) ThrowFileError("Could not sync mapped file");
#else
            if (::fsync(_file.Value) != 0) ThrowFileError("Could not sync mapped file");
#endif
            Log(FileMappedMemoryLogLevel::Trace, "sync", 0, 0);
        }

        public: void Flush()
        {
            std::lock_guard lock(_operationMutex);
            FlushView(0, _mapping.Capacity());
        }
        public: void Flush(std::size_t offset, std::size_t length)
        {
            std::lock_guard lock(_operationMutex);
            FlushView(offset, length);
        }
        public: bool IsFileMapping() const { return true; }

        public: void Sync()
        {
            std::lock_guard lock(_operationMutex);
            FlushView(0, _mapping.Capacity());
            if (!this->IsReadOnly()) SyncFile();
        }
        public: std::shared_future<void> FlushAsync(std::stop_token cancellation = {})
        {
            std::lock_guard lock(_workerMutex);
            if (_closing) throw std::logic_error("The mapped file is closing.");
            std::erase_if(_async, [](auto& task) { return task.wait_for(std::chrono::seconds(0)) == std::future_status::ready; });
            auto task = std::async(std::launch::async, [this, cancellation]
            {
                if (!cancellation.stop_requested()) Flush();
            }).share();
            _async.push_back(task);
            return task;
        }
        public: std::future<void> FlushPeriodicallyAsync(std::chrono::milliseconds interval, std::stop_token cancellation = {})
        {
            if (interval <= std::chrono::milliseconds::zero()) throw std::invalid_argument("The flush interval must be positive.");
            std::lock_guard lock(_workerMutex);
            if (_closing) throw std::logic_error("The mapped file is closing.");
            if (_periodic.joinable())
            {
                if (!_periodicFinished.load()) throw std::logic_error("A periodic flush is already running.");
                _periodic.join();
            }
            std::promise<void> completion;
            auto result = completion.get_future();
            _periodicFinished = false;
            try
            {
                _periodic = std::jthread([this, interval, cancellation, completion = std::move(completion)](std::stop_token stop) mutable
                {
                    std::exception_ptr error;
                    try
                    {
                        std::mutex waitMutex;
                        std::condition_variable_any changed;
                        std::stop_source combined;
                        std::stop_callback stopped(stop, [&] { combined.request_stop(); });
                        std::stop_callback cancelled(cancellation, [&] { combined.request_stop(); });
                        std::unique_lock waitLock(waitMutex);
                        while (!combined.stop_requested())
                        {
                            changed.wait_for(waitLock, combined.get_token(), interval, [] { return false; });
                            if (combined.stop_requested()) break;
                            Flush();
                        }
                    }
                    catch (...) { error = std::current_exception(); }
                    _periodicFinished = true;
                    if (error) completion.set_exception(error);
                    else completion.set_value();
                });
            }
            catch (...) { _periodicFinished = true; throw; }
            return result;
        }

        public: void Close()
        {
            StopBackground();
            std::lock_guard lock(_operationMutex);
            if (_file.Value == InvalidHandle) return;
            if (!this->IsReadOnly() && FlushOnDispose) FlushView(0, _mapping.Capacity());
            SetMapping({});
            if (!this->IsReadOnly())
            {
                if (UsedCapacity() != FileSize()) ResizeFile(UsedCapacity());
                if (FlushOnDispose) SyncFile();
            }
            _file.Close();
        }

        // Not virtual unless an interface in TBase declares a virtual destructor, so delete a
        // TemporaryFileMappedResizableDirectMemory through its own type or through such an interface.
        public: ~FileMappedResizableDirectMemoryWithMapper()
        {
            try { Close(); }
            catch (...) { Log(FileMappedMemoryLogLevel::Warning, "release-failed", 0, _mapping.Capacity()); }
        }
    };

    template <typename... TBase>
    using BasicFileMappedResizableDirectMemory = FileMappedResizableDirectMemoryWithMapper<IMapper, TBase...>;

    using FileMappedResizableDirectMemory = BasicFileMappedResizableDirectMemory<>;
}
