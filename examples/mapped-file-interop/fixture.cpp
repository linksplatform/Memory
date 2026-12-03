#include <Platform.Memory.h>

#include <cstdint>
#include <iostream>
#include <limits>
#include <optional>
#include <string_view>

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
    bool overflowRejected = false;
    try
    {
        FileMappedResizableDirectMemory memory(path.string(), (std::numeric_limits<std::size_t>::max)());
    }
    catch (const std::length_error&)
    {
        overflowRejected = true;
    }
    Check(overflowRejected, path, "overflowing reservation was accepted");
    Check(std::filesystem::file_size(path) == 1 && std::ifstream(path, std::ios::binary).get() == 'Z',
        path, "overflow changed file contents");
    std::filesystem::remove(path);
}

int main(int argc, const char* argv[])
{
    if (argc != 3 || (std::string_view(argv[1]) != "write" && std::string_view(argv[1]) != "read"))
    {
        std::cerr << "Expected write|read DIRECTORY\n";
        return 1;
    }
    const auto page = FileMappedResizableDirectMemory::MinimumCapacity;
    const auto writing = std::string_view(argv[1]) == "write";
    try
    {
        if (writing)
        {
            CheckReservations(argv[2], page);
        }
        for (std::size_t count : {std::size_t{0}, std::size_t{3}, page / 8, page / 8 + 1})
        {
            const auto path = std::filesystem::path(argv[2]) / (std::to_string(count) + ".bin");
            const auto length = count * sizeof(std::uint64_t);
            const auto reservation = std::max(page, (length + page - 1) / page * page);
            if (writing)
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
