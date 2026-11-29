#include <Platform.Memory.h>

#include <cstdint>
#include <iostream>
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
