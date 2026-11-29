#include <Platform.Memory.h>

#include <cstdint>
#include <iostream>
#include <limits>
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

void CheckReservations(const std::filesystem::path& directory)
{
    const auto page = FileMappedResizableDirectMemory::MinimumCapacity;
    struct ReservationCase
    {
        std::size_t length;
        std::size_t minimum;
        std::size_t expected;
    };
    const ReservationCase cases[] = {
        {2 * page, page, 2 * page},
        {0, 0, page},
        {page - 1, 1, page},
        {page + 1, page, 2 * page},
        {0, 2 * page, 2 * page},
        {page, page + 1, 2 * page},
        {2 * page + 1, page + 1, 3 * page}
    };

    for (const auto& testCase : cases)
    {
        const auto name = "reservation-" + std::to_string(testCase.length)
            + "-" + std::to_string(testCase.minimum) + ".bin";
        const auto path = directory / name;
        std::ofstream(path, std::ios::binary).close();
        std::filesystem::resize_file(path, testCase.length);
        FileMappedResizableDirectMemory memory(path.string(), testCase.minimum);
        Check(memory.UsedCapacity() == testCase.length, path, "unexpected logical length");
        Check(memory.ReservedCapacity() == testCase.expected, path, "unexpected reservation");
        Check(std::filesystem::file_size(path) == testCase.expected, path, "unexpected open file length");
        memory.Close();
        Check(std::filesystem::file_size(path) == testCase.length, path, "unexpected closed file length");
    }

    const auto path = directory / "reservation-overflow.bin";
    std::ofstream(path, std::ios::binary).put('x');
    bool overflowRejected = false;
    try
    {
        FileMappedResizableDirectMemory memory(path.string(), std::numeric_limits<std::size_t>::max());
    }
    catch (const std::length_error&)
    {
        overflowRejected = true;
    }
    Check(overflowRejected, path, "overflowing reservation was accepted");
    Check(std::filesystem::file_size(path) == 1, path, "overflow changed file length");
}

int main(int argc, const char* argv[])
{
    const auto mode = argc == 3 ? std::string_view(argv[1]) : std::string_view{};
    if (mode != "write" && mode != "read" && mode != "check-reservation")
    {
        std::cerr << "Expected write|read|check-reservation DIRECTORY\n";
        return 1;
    }
    const auto page = FileMappedResizableDirectMemory::MinimumCapacity;
    try
    {
        if (mode == "check-reservation")
        {
            CheckReservations(argv[2]);
            return 0;
        }
        for (std::size_t count : {std::size_t{0}, std::size_t{3}, page / 8, page / 8 + 1})
        {
            const auto path = std::filesystem::path(argv[2]) / (std::to_string(count) + ".bin");
            const auto length = count * sizeof(std::uint64_t);
            const auto reservation = std::max(page, (length + page - 1) / page * page);
            if (mode == "write")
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
