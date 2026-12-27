#include <array>
#include <cstddef>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <limits>
#include <stdexcept>
#include <string>
#include <type_traits>
#include <utility>
#include <thread>

#include "IMemory.h"
#include "IArrayMemory.h"
#include "FileArrayMemory.h"

namespace
{
    using Platform::Memory::FileArrayMemory;

    struct TestFile
    {
        std::filesystem::path Path;

        explicit TestFile(const char* name) : Path(name)
        {
            std::filesystem::remove(Path);
        }

        ~TestFile()
        {
            std::error_code error;
            std::filesystem::remove(Path, error);
        }
    };

    void Expect(bool condition, const char* message)
    {
        if (!condition)
        {
            throw std::runtime_error(message);
        }
    }

    template <typename TException, typename TOperation>
    void ExpectException(TOperation operation, const char* message)
    {
        try
        {
            operation();
        }
        catch (const TException&)
        {
            return;
        }
        throw std::runtime_error(message);
    }

    void ConcurrentPushAndResize()
    {
        auto memory = FileArrayMemory<int>::Temporary();
        std::array<std::size_t, 64> slots{};
        {
            std::array<std::jthread, 4> workers;
            int first = 1;
            for (auto& worker : workers)
            {
                worker = std::jthread([&, first] {
                    for (int i = first; i < first + 16; ++i) slots[static_cast<std::size_t>(i - 1)] = memory.Push(i);
                });
                first += 16;
            }
        }
        std::vector<int> expected(slots.size());
        for (std::size_t i = 0; i < slots.size(); ++i)
        {
            Expect(expected.at(slots[i]) == 0, "Push returned a duplicate slot");
            expected[slots[i]] = static_cast<int>(i + 1);
        }
        Expect(memory.ToArray() == expected, "Push must return unique slots");
        memory.SetLength(1);
        memory.SetLength(3);
        memory.Sync();
        Expect(memory.ToArray() == std::vector<int>{expected[0], 0, 0}, "Resize must remove stale bytes");
    }

    void FileArrayLogsOffsetsAndLengthsInBytes()
    {
        const TestFile file("logged.bin");
        std::vector<std::string> events;
        FileArrayMemory<int> memory(file.Path, [&](const auto& entry)
        {
            events.emplace_back(entry.Operation);
            if (entry.Operation == "append" && entry.Offset == 2 * sizeof(int)) events.emplace_back("offset");
            throw std::runtime_error("diagnostic provider failed");
        });
        memory.SetLength(2);
        memory.Push(7);
        memory.Sync();
        Expect(events == std::vector<std::string>{"set-length", "append", "offset", "sync"}, "Unexpected file diagnostics");
        Expect(memory.Get(2) == 7, "A logging failure must not interrupt writes");
    }

    void OverwriteExistingElements()
    {
        const TestFile file("existing.bin");
        using Element = std::uint64_t;
        constexpr std::array<Element, 4> initial{11, 0x0D1A0A1122334455, 33, 44};
        {
            std::ofstream output(file.Path, std::ios::binary);
            Expect(static_cast<bool>(output.write(reinterpret_cast<const char*>(initial.data()), sizeof(initial))),
                   "Could not prepare the four-element file");
        }

        {
            FileArrayMemory<Element> memory(file.Path);
            Expect(memory.Size() == 32 && memory.Length() == 4, "A 32-byte uint64_t file must report 32 bytes and four elements");
            Expect(static_cast<Element>(memory[1]) == initial[1], "Binary reads must preserve LF, CR and Ctrl-Z");
            const auto overwritten = memory[2];
            memory[2] = 7;
            Expect(static_cast<Element>(overwritten) == 7, "The overwritten element must be readable immediately");
            Expect(memory.Size() == 32 && memory.Length() == 4, "Overwriting an element must preserve the file size");
        }

        constexpr std::array<Element, 4> expected{initial[0], initial[1], 7, initial[3]};
        std::array<Element, 4> actual{};
        std::ifstream input(file.Path, std::ios::binary);
        Expect(static_cast<bool>(input.read(reinterpret_cast<char*>(actual.data()), sizeof(actual))) && actual == expected,
               "Overwriting index 2 must change only its eight bytes on disk");
        Expect(input.peek() == std::char_traits<char>::eof(), "Overwriting must preserve the exact file length");
    }

    void CreateFileAndKeepProxiesIndependent()
    {
        const TestFile file("created.bin");
        using Element = std::uint64_t;
        constexpr Element binaryValue = 0x1122330A0D1A4455;
        {
            FileArrayMemory<Element> memory(file.Path);
            Expect(std::filesystem::exists(file.Path) && memory.Size() == 0 && memory.Length() == 0,
                   "Opening a missing file must create it empty");

            const auto first = memory[0];
            auto second = memory[1];
            const auto third = memory[2];
            memory[1] = binaryValue;
            memory[0] = 17;
            Expect(static_cast<Element>(first) == 17 && static_cast<Element>(second) == binaryValue,
                   "Saved proxies must retain their own indices");

            second = first;
            memory[2] = memory[1];
            Expect(static_cast<Element>(third) == 17, "Proxy assignment must copy the element value");
            memory[1] = binaryValue;
            Expect(memory.Length() == 3 && memory.Size() == 3 * sizeof(Element),
                   "Writes extending the file must update the element count");
        }

        std::fstream stream(file.Path, std::ios::in | std::ios::out | std::ios::binary);
        FileArrayMemory<Element> reopened(std::move(stream), file.Path);
        ExpectException<std::logic_error>([&] { reopened.SetLength(1); }, "Cannot resize an opaque stream");
        ExpectException<std::logic_error>([&] { reopened.Sync(); }, "Cannot sync an opaque stream");
        Expect(reopened.length() == 3 && reopened.size() == 3 * sizeof(Element) && static_cast<Element>(reopened[0]) == 17 &&
                   static_cast<Element>(reopened[1]) == binaryValue && static_cast<Element>(reopened[2]) == 17,
               "A supplied binary stream must read all persisted elements after reopening");
        Expect(std::filesystem::file_size(file.Path) == 3 * sizeof(Element),
               "Binary writes must preserve the exact file length when values contain LF");
    }

    void RejectUnrepresentableAndIncompleteReads()
    {
        const TestFile file("partial.bin");
        using Element = std::uint64_t;
        constexpr Element initial = 23;
        {
            std::ofstream output(file.Path, std::ios::binary);
            output.write(reinterpret_cast<const char*>(&initial), sizeof(initial)).put('x');
            Expect(static_cast<bool>(output), "Could not prepare the file with a trailing byte");
        }

        FileArrayMemory<Element> memory(file.Path);
        Expect(memory.Size() == sizeof(Element) + 1 && memory.Length() == 1,
               "A trailing byte must count in Size but not as a complete element");
        ExpectException<std::out_of_range>([&] { static_cast<void>(static_cast<Element>(memory[1])); },
                                           "Reading an incomplete element must throw std::out_of_range");
        ExpectException<std::out_of_range>([&] { static_cast<void>(memory.Get(1)); },
                                           "Get must reject an incomplete element");
        Expect(static_cast<Element>(memory[0]) == initial, "A failed read must leave subsequent reads usable");
        ExpectException<std::out_of_range>([&] { static_cast<void>(static_cast<Element>(memory[2])); },
                                           "A read past the end must throw std::out_of_range");
        Expect(memory.Length() == 1, "A failed read must leave Length usable");

        // This is the first index whose complete element would exceed the stream offset range.
        constexpr auto unrepresentableIndex = static_cast<std::uintmax_t>((std::numeric_limits<std::streamoff>::max)()) /
                                              sizeof(Element);
        if constexpr (unrepresentableIndex <= (std::numeric_limits<std::size_t>::max)())
        {
            ExpectException<std::out_of_range>([&] { memory[static_cast<std::size_t>(unrepresentableIndex)] = 99; },
                                               "A write with an unrepresentable byte range must fail before seeking");
        }
        memory[1] = 29;
        Expect(memory.Length() == 2 && memory.Get(0) == initial && static_cast<Element>(memory[1]) == 29,
               "Writing after failed access must preserve the first element and complete the second one");
    }

    void AccessThroughInterface()
    {
        const TestFile file("interface.bin");
        using Element = std::uint32_t;
        FileArrayMemory<Element, Platform::Memory::IArrayMemory<Element>> memory(file.Path);
        Platform::Memory::IArrayMemory<Element>& array = memory;
        array.Set(0, 5);
        array.Set(1, 6);
        Expect(array.Length() == 2 && array.Size() == 2 * sizeof(Element), "Set must extend the file through the interface");
        Expect(array.Get(0) == 5 && array.Get(1) == 6, "Get must read the values written by Set");
        ExpectException<std::out_of_range>([&] { static_cast<void>(array.Get(2)); },
                                           "Get must reject an index equal to Length()");
    }

    void ReadThroughConstInterface()
    {
        const TestFile file("const.bin");
        using Element = std::uint16_t;
        FileArrayMemory<Element, Platform::Memory::IArrayMemory<Element>> memory(file.Path);
        memory.Set(0, 7);
        memory.Set(1, 8);

        const Platform::Memory::IArrayMemory<Element>& array = memory;
        const auto& constMemory = memory;
        Expect(array.Size() == 2 * sizeof(Element) && array.length() == 2, "Size and Length must be callable on a const reference");
        Expect(array.Get(1) == 8 && array[0] == 7 && constMemory[1] == 8, "Const reads must return the stored values");
        ExpectException<std::out_of_range>([&] { static_cast<void>(constMemory[2]); },
                                           "Const operator[] must reject an index equal to Length()");
    }

    void RejectInvalidPath()
    {
        const TestFile file("missing-parent");
        const auto path = file.Path / "array.bin";
        try
        {
            FileArrayMemory<std::uint64_t> memory(path);
        }
        catch (const std::ios_base::failure& error)
        {
            const std::string expected = "File stored memory block at '" + path.string() + "' path.";
            Expect(std::string(error.what()).find(expected) != std::string::npos,
                   "The open error must describe the file with ObjectName");
            return;
        }
        throw std::runtime_error("Opening a file in a missing directory must report an error");
    }

    void DescribeFileWithObjectName()
    {
        const TestFile file("object-name.bin");
        const FileArrayMemory<std::uint8_t> memory(file.Path);
        Expect(memory.ObjectName() == "File stored memory block at '" + file.Path.string() + "' path.",
               "ObjectName must match the C# FileArrayMemory text");
    }

    // TElement must be trivially copyable, like `where TElement : struct` in C#.
    template <typename TElement>
    concept FileArrayElement = requires { sizeof(FileArrayMemory<TElement>); };
    static_assert(FileArrayElement<std::uint64_t>);
    static_assert(FileArrayElement<std::array<std::byte, 3>>);
    static_assert(!FileArrayElement<std::string>);
}

int main()
{
    try
    {
        ConcurrentPushAndResize();
        FileArrayLogsOffsetsAndLengthsInBytes();
        OverwriteExistingElements();
        CreateFileAndKeepProxiesIndependent();
        RejectUnrepresentableAndIncompleteReads();
        AccessThroughInterface();
        ReadThroughConstInterface();
        RejectInvalidPath();
        DescribeFileWithObjectName();
        return 0;
    }
    catch (const std::exception& error)
    {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
