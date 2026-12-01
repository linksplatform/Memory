#include "FileMappedResizableDirectMemory.hpp"
#include <sys/stat.h>
#if defined(_WIN32)
#include <io.h>
#endif

namespace Platform {
namespace Memory {

FileMappedResizableDirectMemory::FileMappedResizableDirectMemory(const std::filesystem::path& path,
                                                                 bool createIfNotExists)
    : filePath_(path) {
    // Open or create the file.
    int flags = O_RDWR;
    if (createIfNotExists) {
        flags |= O_CREAT;
    }
    fileDescriptor_ = ::open(filePath_.c_str(), flags, 0666);
    if (fileDescriptor_ == -1) {
        throw std::runtime_error("Failed to open or create file: " + filePath_.string());
    }

    // Determine current file size.
    std::size_t fileSize = 0;
    struct stat st;
    if (fstat(fileDescriptor_, &st) == 0) {
        fileSize = static_cast<std::size_t>(st.st_size);
    } else {
        ::close(fileDescriptor_);
        throw std::runtime_error("Failed to stat file: " + filePath_.string());
    }

    usedCapacity_ = fileSize;
    mapFile(usedCapacity_);
}

FileMappedResizableDirectMemory::FileMappedResizableDirectMemory(FileMappedResizableDirectMemory&& other) noexcept
    : filePath_(std::move(other.filePath_)),
      fileDescriptor_(other.fileDescriptor_),
      mappedPtr_(other.mappedPtr_),
      mappedSize_(other.mappedSize_),
      usedCapacity_(other.usedCapacity_),
      closed_(other.closed_) {
    other.fileDescriptor_ = -1;
    other.mappedPtr_ = nullptr;
    other.mappedSize_ = 0;
    other.closed_ = true;
}

FileMappedResizableDirectMemory& FileMappedResizableDirectMemory::operator=(FileMappedResizableDirectMemory&& other) noexcept {
    if (this != &other) {
        Close();
        filePath_ = std::move(other.filePath_);
        fileDescriptor_ = other.fileDescriptor_;
        mappedPtr_ = other.mappedPtr_;
        mappedSize_ = other.mappedSize_;
        usedCapacity_ = other.usedCapacity_;
        closed_ = other.closed_;

        other.fileDescriptor_ = -1;
        other.mappedPtr_ = nullptr;
        other.mappedSize_ = 0;
        other.closed_ = true;
    }
    return *this;
}

FileMappedResizableDirectMemory::~FileMappedResizableDirectMemory() {
    if (!closed_) {
        try {
            Close();
        } catch (...) {
            // Destructor must not throw.
        }
    }
}

std::size_t FileMappedResizableDirectMemory::UsedCapacity() const noexcept {
    return usedCapacity_;
}

void FileMappedResizableDirectMemory::SetUsedCapacity(std::size_t bytes) {
    if (bytes == usedCapacity_) {
        return;
    }
    // Resize the mapping.
    unmapFile();
    usedCapacity_ = bytes;
    mapFile(usedCapacity_);
}

void FileMappedResizableDirectMemory::Close() {
    if (closed_) return;

    // Flush changes.
    if (mappedPtr_ && mappedSize_ > 0) {
#if defined(_WIN32)
        FlushViewOfFile(mappedPtr_, mappedSize_);
#else
        msync(mappedPtr_, mappedSize_, MS_SYNC);
#endif
    }

    // Unmap and truncate file.
    unmapFile();
    if (ftruncate(fileDescriptor_, static_cast<off_t>(usedCapacity_)) != 0) {
        ::close(fileDescriptor_);
        throw std::runtime_error("Failed to truncate file: " + filePath_.string());
    }

    ::close(fileDescriptor_);
    fileDescriptor_ = -1;
    closed_ = true;
}

void FileMappedResizableDirectMemory::mapFile(std::size_t size) {
    // Ensure the file is at least `size` bytes.
    if (size > 0) {
        // Do not truncate file here - only truncate on Close()
#if defined(_WIN32)
        // On Windows, extend the file using SetFilePointerEx and SetEndOfFile.
        HANDLE hFile = reinterpret_cast<HANDLE>(_get_osfhandle(fileDescriptor_));
        LARGE_INTEGER li;
        li.QuadPart = static_cast<LONGLONG>(size);
        if (!SetFilePointerEx(hFile, li, nullptr, FILE_BEGIN)) {
            ::close(fileDescriptor_);
            fileDescriptor_ = -1;
            throw std::runtime_error("Failed to position file for mapping: " + filePath_.string());
        }
        if (!SetEndOfFile(hFile)) {
            ::close(fileDescriptor_);
            fileDescriptor_ = -1;
            throw std::runtime_error("Failed to extend file for mapping: " + filePath_.string());
        }
#else
        // POSIX implementation: write a single byte at size-1 to extend the file.
        // Ensure the file is at least `size` bytes without modifying existing content.
        if (::lseek(fileDescriptor_, static_cast<off_t>(size - 1), SEEK_SET) == -1) {
            ::close(fileDescriptor_);
            fileDescriptor_ = -1;
            throw std::runtime_error("Failed to position file for mapping: " + filePath_.string());
        }
        // Only write if we're extending the file beyond its current size
        {
            struct stat st;
            if (fstat(fileDescriptor_, &st) == -1) {
                ::close(fileDescriptor_);
                fileDescriptor_ = -1;
                throw std::runtime_error("Failed to get file size for mapping: " + filePath_.string());
            }
            std::size_t currentSize = static_cast<std::size_t>(st.st_size);
            if (size > currentSize) {
                char* temp = new (std::nothrow) char[1];
                if (!temp) {
                    ::close(fileDescriptor_);
                    fileDescriptor_ = -1;
                    throw std::runtime_error("Memory allocation failed while extending file: " + filePath_.string());
                }
                if (::write(fileDescriptor_, temp, 1) != 1) {
                    delete[] temp;
                    ::close(fileDescriptor_);
                    fileDescriptor_ = -1;
                    throw std::runtime_error("Failed to extend file for mapping: " + filePath_.string());
                }
                delete[] temp;
            }
        }
#endif
    }

    if (size == 0) {
        mappedPtr_ = nullptr;
        mappedSize_ = 0;
        return;
    }

#if defined(_WIN32)
    HANDLE hFile = reinterpret_cast<HANDLE>(_get_osfhandle(fileDescriptor_));
    HANDLE hMap = CreateFileMappingW(hFile, nullptr, PAGE_READWRITE, 0, static_cast<DWORD>(size), nullptr);
    if (!hMap) {
        ::close(fileDescriptor_);
        fileDescriptor_ = -1;
        throw std::runtime_error("CreateFileMapping failed");
    }
    mappedPtr_ = MapViewOfFile(hMap, FILE_MAP_WRITE, 0, 0, size);
    CloseHandle(hMap);
    if (!mappedPtr_) {
        ::close(fileDescriptor_);
        throw std::runtime_error("MapViewOfFile failed");
    }
#else
    mappedPtr_ = ::mmap(nullptr, size, PROT_READ | PROT_WRITE, MAP_SHARED, fileDescriptor_, 0);
    if (mappedPtr_ == MAP_FAILED) {
        mappedPtr_ = nullptr;
        ::close(fileDescriptor_);
        fileDescriptor_ = -1;
        throw std::runtime_error("mmap failed");
    }
#endif
    mappedSize_ = size;
}

void FileMappedResizableDirectMemory::unmapFile() {
    if (mappedPtr_ && mappedSize_ > 0) {
#if defined(_WIN32)
        UnmapViewOfFile(mappedPtr_);
#else
        ::munmap(mappedPtr_, mappedSize_);
#endif
        mappedPtr_ = nullptr;
        mappedSize_ = 0;
    }
}

} // namespace Memory
} // namespace Platform