#include <Platform.Memory.h>

#include <cstdint>
#include <iostream>
#include <string_view>

#ifdef __linux__
#include <sys/resource.h>
#endif

using Platform::Memory::FileMappedResizableDirectMemory;

void Check(bool condition, const std::filesystem::path& path, const char* description)
{
    if (!condition)
    {
        throw std::runtime_error(path.string() + ": " + description);
    }
}

std::uint64_t Value(std::size_t index, std::size_t count)
{
    return index == count - 1 ? 0 : UINT64_C(0x0102030405060708) + index;
}

void Write(const std::filesystem::path& path, std::size_t count, std::size_t reservation)
{
    FileMappedResizableDirectMemory source(path.string());
    FileMappedResizableDirectMemory memory(std::move(source));
    source.Close();
    memory.ReservedCapacity(reservation);
    memory.UsedCapacity(count * sizeof(std::uint64_t));
    Check(std::filesystem::file_size(path) == reservation, path, "unexpected open file length");
    auto* values = reinterpret_cast<std::uint64_t*>(memory.Pointer());
    for (std::size_t i = 0; i < count; ++i)
    {
        values[i] = Value(i, count);
    }
    // The empty and multi-page cases use the destructor.
    if (count == 3)
    {
        memory.Close();
        memory.Close();
        Check(memory.Pointer() == nullptr, path, "close left a mapped pointer");
    }
}

void Read(const std::filesystem::path& path, std::size_t count, std::size_t reservation)
{
    FileMappedResizableDirectMemory memory(path.string());
    Check(memory.ReservedCapacity() == reservation, path, "unexpected reopened reservation");
    Check(std::filesystem::file_size(path) == reservation, path, "unexpected open file length");
    Check(memory.UsedCapacity() == count * sizeof(std::uint64_t), path, "unexpected logical length");
    const auto* values = reinterpret_cast<const std::uint64_t*>(memory.Pointer());
    for (std::size_t i = 0; i < count; ++i)
    {
        Check(values[i] == Value(i, count), path, "unexpected value");
    }
}

void CheckResize(const std::filesystem::path& path)
{
    FileMappedResizableDirectMemory memory(path.string());
    const auto page = FileMappedResizableDirectMemory::MinimumCapacity;
    constexpr std::size_t used = 3;
    memory.UsedCapacity(used);
    auto* original = static_cast<unsigned char*>(memory.Pointer());
    original[0] = 42;
    original[used - 1] = 17;

#ifdef __linux__
    // Let file growth succeed but deny the replacement mmap and any attempt
    // to recreate the old view. The process keeps its existing mappings.
    rlimit previousLimit{};
    Check(::getrlimit(RLIMIT_AS, &previousLimit) == 0, path, "could not read address-space limit");
    const rlimit limited{1, previousLimit.rlim_max};
    Check(::setrlimit(RLIMIT_AS, &limited) == 0, path, "could not limit address space");
    std::error_code resizeError;
    try
    {
        memory.ReservedCapacity(2 * page);
    }
    catch (const std::system_error& error)
    {
        resizeError = error.code();
    }
    catch (...)
    {
        ::setrlimit(RLIMIT_AS, &previousLimit);
        throw;
    }
    Check(::setrlimit(RLIMIT_AS, &previousLimit) == 0, path, "could not restore address-space limit");
    Check(resizeError == std::errc::not_enough_memory, path, "replacement mmap did not fail as expected");
    Check(memory.Pointer() == original, path, "failed remap lost the original pointer");
#elif defined(_WIN32)
    // An independent mapping prevents Windows from truncating the file.
    std::error_code mappingError;
    auto otherView = mio::make_mmap_sink(path.native(), 0, page, mappingError);
    Check(!mappingError, path, "could not map independent view");
    bool shrinkFailed = false;
    try
    {
        // The temporary-file adapter can pass an old reservation of zero
        // while the underlying file already has a live view.
        memory.OnReservedCapacityChanged(0, used);
    }
    catch (const std::system_error&)
    {
        shrinkFailed = true;
    }
    Check(shrinkFailed, path, "truncation succeeded with another live view");
    otherView.unmap();
#endif

    Check(memory.Pointer() != nullptr, path, "failed resize left no mapping");
    Check(memory.ReservedCapacity() == page, path, "failed resize changed the reservation");
    Check(memory.UsedCapacity() == used, path, "failed resize changed the used length");
    Check(std::filesystem::file_size(path) == page, path, "failed resize changed the file length");
    auto* bytes = static_cast<unsigned char*>(memory.Pointer());
    Check(bytes[0] == 42 && bytes[used - 1] == 17, path, "failed resize lost data");
    bytes[1] = 23;

    memory.ReservedCapacity(2 * page + 1);
    Check(std::filesystem::file_size(path) == 2 * page + 1, path, "growth ignored the reservation");
    bytes = static_cast<unsigned char*>(memory.Pointer());
    bytes[2 * page] = 99;
    memory.ReservedCapacity(used + 1);
    Check(memory.ReservedCapacity() == used + 1, path, "shrink ignored the reservation");
    Check(std::filesystem::file_size(path) == used + 1, path, "shrink left the file too long");
    memory.Close();
    Check(std::filesystem::file_size(path) == used, path, "close left the file too long");

    FileMappedResizableDirectMemory reopened(path.string());
    Check(reopened.UsedCapacity() == used, path, "reopen lost the used length");
    bytes = static_cast<unsigned char*>(reopened.Pointer());
    Check(bytes[0] == 42 && bytes[1] == 23 && bytes[used - 1] == 17, path, "reopen lost resized data");
    reopened.UsedCapacity(0);
    reopened.ReservedCapacity(0);
    Check(reopened.Pointer() == nullptr, path, "zero capacity left a mapped pointer");
    Check(std::filesystem::file_size(path) == 0, path, "zero capacity left a nonempty file");
    reopened.ReservedCapacity(1);
    Check(reopened.Pointer() != nullptr, path, "growth from zero left no view");
    Check(std::filesystem::file_size(path) == 1, path, "growth from zero changed the requested length");
}

int main(int argc, const char* argv[])
{
    const auto action = argc == 3 ? std::string_view(argv[1]) : std::string_view{};
    if (action != "write" && action != "read" && action != "verify-resize")
    {
        std::cerr << "Expected write|read|verify-resize DIRECTORY\n";
        return 1;
    }
    const auto page = FileMappedResizableDirectMemory::MinimumCapacity;
    try
    {
        if (action == "verify-resize")
        {
            CheckResize(std::filesystem::path(argv[2]) / "resize.bin");
            return 0;
        }
        for (std::size_t count : {std::size_t{0}, std::size_t{3}, page / 8, page / 8 + 1})
        {
            const auto path = std::filesystem::path(argv[2]) / (std::to_string(count) + ".bin");
            const auto length = count * sizeof(std::uint64_t);
            const auto reservation = std::max(page, (length + page - 1) / page * page);
            if (action == "write")
            {
                Write(path, count, reservation + page);
            }
            else
            {
                Check(std::filesystem::file_size(path) == length, path, "unexpected fixture length");
                Read(path, count, reservation);
            }
            Check(std::filesystem::file_size(path) == length, path, "unexpected closed file length");
        }
    }
    catch (const std::exception& error)
    {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
