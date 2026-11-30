#ifndef FILEMAPPEDRESIZABLEDIRECTMEMORY_HPP
#define FILEMAPPEDRESIZABLEDIRECTMEMORY_HPP

#include <cstddef>
#include <string>
#include <vector>
#include <filesystem>
#include <stdexcept>

#if defined(_WIN32)
#include <windows.h>
#else
#include <sys/mman.h>
#include <fcntl.h>
#include <unistd.h>
#endif

namespace Platform {
namespace Memory {

/**
 * @brief A simple wrapper around a memory‑mapped file that can be resized.
 *
 * This implementation mirrors the behaviour described in the README for the
 * C# version: it stores raw native‑endian bytes without a header, allows the
 * caller to set the used capacity (in bytes) before closing, and truncates the
 * file to that length on Close().
 *
 * The class is deliberately lightweight – it does not expose the raw pointer
 * directly, but provides access to the underlying byte buffer via `data()`.
 *
 * Note: Error handling is performed via exceptions; callers should catch
 * std::runtime_error (or derived) to handle I/O errors.
 */
class FileMappedResizableDirectMemory {
public:
    /**
     * @brief Opens an existing file or creates a new one.
     *
     * @param path Path to the file.
     * @param createIfNotExists If true, a missing file will be created.
     *
     * @throws std::runtime_error on failure to open or create the file.
     */
    explicit FileMappedResizableDirectMemory(const std::filesystem::path& path,
                                              bool createIfNotExists = true);

    // Non‑copyable, movable.
    FileMappedResizableDirectMemory(const FileMappedResizableDirectMemory&) = delete;
    FileMappedResizableDirectMemory& operator=(const FileMappedResizableDirectMemory&) = delete;
    FileMappedResizableDirectMemory(FileMappedResizableDirectMemory&&) noexcept;
    FileMappedResizableDirectMemory& operator=(FileMappedResizableDirectMemory&&) noexcept;

    ~FileMappedResizableDirectMemory();

    /** Returns the current file length in bytes (the used capacity). */
    std::size_t UsedCapacity() const noexcept;

    /**
     * @brief Sets the logical used capacity.
     *
     * The caller may increase or decrease the logical length. The actual file
     * size on disk is not changed until Close() is called.
     *
     * @param bytes New used capacity in bytes. Must be a multiple of the
     *              element size used by the caller.
     */
    void SetUsedCapacity(std::size_t bytes);

    /** Flushes changes, unmaps the view and truncates the file to UsedCapacity(). */
    void Close();

    /** Returns a pointer to the mapped memory region. */
    unsigned char* data() noexcept { return static_cast<unsigned char*>(mappedPtr_); }
    const unsigned char* data() const noexcept { return static_cast<const unsigned char*>(mappedPtr_); }

private:
    void mapFile(std::size_t size);
    void unmapFile();

    std::filesystem::path filePath_;
    int fileDescriptor_{-1};
    void* mappedPtr_{nullptr};
    std::size_t mappedSize_{0};
    std::size_t usedCapacity_{0};
    bool closed_{false};
};

} // namespace Memory
} // namespace Platform

#endif // FILEMAPPEDRESIZABLEDIRECTMEMORY_HPP