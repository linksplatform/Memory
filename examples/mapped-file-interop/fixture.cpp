#include <Platform.Memory.h>

#include <cstdint>
#include <fstream>
#include <iostream>
#include <limits>
#include <optional>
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
    memory.Reserve(reservation - memory.Size());
    memory.Resize(count * sizeof(std::uint64_t));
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

void CheckReservations(const std::filesystem::path& directory, std::size_t page)
{
    const auto path = directory / "reservation.bin";
    struct ReservationCase
    {
        std::size_t length;
        std::optional<std::size_t> minimum;
        std::size_t reservation;
    };
    const ReservationCase cases[] = {
        {2 * page, std::nullopt, 2 * page},
        {0, std::nullopt, page},
        {1, std::nullopt, page},
        {page - 1, std::nullopt, page},
        {page, std::nullopt, page},
        {page + 1, std::nullopt, 2 * page},
        {0, 0, page},
        {0, 2 * page, 2 * page},
        {page, page + 1, 2 * page},
        {2 * page, page + 1, 2 * page},
        {3 * page + 1, page + 1, 4 * page}
    };
    for (const auto& testCase : cases)
    {
        std::ofstream(path, std::ios::binary).close();
        std::filesystem::resize_file(path, testCase.length);
        auto memory = testCase.minimum
            ? FileMappedResizableDirectMemory(path.string(), *testCase.minimum)
            : FileMappedResizableDirectMemory(path.string());
        Check(memory.UsedCapacity() == testCase.length, path, "unexpected logical length");
        if (memory.ReservedCapacity() != testCase.reservation)
        {
            throw std::runtime_error(
                "Expected " + std::to_string(testCase.reservation) + " reserved bytes, got "
                + std::to_string(memory.ReservedCapacity()) + " for " + std::to_string(testCase.length)
                + " bytes with minimum " + (testCase.minimum ? std::to_string(*testCase.minimum) : "default"));
        }
        Check(std::filesystem::file_size(path) == testCase.reservation, path, "unexpected open file length");
        memory.Close();
        Check(std::filesystem::file_size(path) == testCase.length, path, "unexpected closed file length");
    }

    std::ofstream(path, std::ios::binary).put('Z');
    for (const auto minimum : {
        static_cast<std::size_t>((std::numeric_limits<std::ptrdiff_t>::max)()),
        (std::numeric_limits<std::size_t>::max)()
    })
    {
        bool overflowRejected = false;
        try
        {
            FileMappedResizableDirectMemory memory(path.string(), minimum);
        }
        catch (const std::length_error&)
        {
            overflowRejected = true;
        }
        Check(overflowRejected, path, "overflowing reservation was accepted");
        Check(std::filesystem::file_size(path) == 1 && std::ifstream(path, std::ios::binary).get() == 'Z',
            path, "overflow changed file contents");
    }
    std::filesystem::remove(path);
}

void CheckResize(const std::filesystem::path& path)
{
    FileMappedResizableDirectMemory memory(path.string());
    const auto page = FileMappedResizableDirectMemory::MinimumCapacity;
    constexpr std::size_t used = 3;
    memory.Resize(used);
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
        memory.Reserve(2 * page - used);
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
        // Recover using the actual view length even if the supplied old
        // reservation is stale.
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

    memory.Reserve(2 * page + 1 - used);
    Check(std::filesystem::file_size(path) == 2 * page + 1, path, "growth ignored the reservation");
    bytes = static_cast<unsigned char*>(memory.Pointer());
    bytes[2 * page] = 99;
    memory.Resize(used + 1);
    memory.ShrinkToFit();
    memory.Resize(used);
    Check(memory.ReservedCapacity() == used + 1, path, "shrink ignored the reservation");
    Check(std::filesystem::file_size(path) == used + 1, path, "shrink left the file too long");
    memory.Close();
    Check(std::filesystem::file_size(path) == used, path, "close left the file too long");

    FileMappedResizableDirectMemory reopened(path.string());
    Check(reopened.UsedCapacity() == used, path, "reopen lost the used length");
    bytes = static_cast<unsigned char*>(reopened.Pointer());
    Check(bytes[0] == 42 && bytes[1] == 23 && bytes[used - 1] == 17, path, "reopen lost resized data");
    reopened.Resize(0);
    reopened.ShrinkToFit();
    Check(reopened.Pointer() == nullptr, path, "zero capacity left a mapped pointer");
    Check(std::filesystem::file_size(path) == 0, path, "zero capacity left a nonempty file");
    reopened.Reserve(1);
    Check(reopened.Pointer() != nullptr, path, "growth from zero left no view");
    Check(std::filesystem::file_size(path) == 1, path, "growth from zero changed the requested length");
}

int main(int argc, const char* argv[])
{
    const auto action = argc == 3 ? std::string_view(argv[1]) : std::string_view{};
    if (action != "write" && action != "read" && action != "check-reservation" && action != "verify-resize")
    {
        std::cerr << "Expected write|read|check-reservation|verify-resize DIRECTORY\n";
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
        if (action == "check-reservation")
        {
            CheckReservations(argv[2], page);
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
