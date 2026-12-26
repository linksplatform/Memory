#include <limits>
#include <DynamicMemory.h>
#include <random>
#include <gtest/gtest.h>
#include <DemandPagedMemory.h>
#include <ResizableDirectMemoryBase.h>

namespace Platform::Memory::Tests
{
    TEST(DemandPagedMemory, AccessesUntouchedPagesAcrossAnUnalignedRange)
    {
        const auto page = Internal::PageSize;
        DemandPagedMemory memory{4 * page + 1};
        ASSERT_EQ(4 * page + 1, memory.Capacity());

        auto first = memory.Bytes(page - 1, 2);
        EXPECT_EQ(std::byte{0}, first[0]);
        EXPECT_EQ(std::byte{0}, first[1]);
        first[0] = std::byte{17};
        first[1] = std::byte{42};

        auto last = memory.Bytes(4 * page, 1);
        EXPECT_EQ(std::byte{0}, last[0]);
        last[0] = std::byte{99};
        EXPECT_EQ(first.data(), memory.Bytes(page - 1, 2).data());
        EXPECT_EQ(std::byte{17}, first[0]);
        EXPECT_EQ(std::byte{42}, first[1]);
        EXPECT_EQ(std::byte{99}, memory.Bytes(4 * page, 1)[0]);
    }

    TEST(DemandPagedMemory, ChecksExactBoundsWithoutAddingOffsetAndLength)
    {
        constexpr auto max = (std::numeric_limits<std::size_t>::max)();
        EXPECT_THROW(DemandPagedMemory{0}, std::invalid_argument);
        EXPECT_THROW(DemandPagedMemory{max}, std::length_error);
        DemandPagedMemory memory{5};
        EXPECT_TRUE(memory.Bytes(5, 0).empty());
        EXPECT_THROW(memory.Bytes(4, 2), std::out_of_range);
        EXPECT_THROW(memory.Bytes(5, max), std::out_of_range);
        EXPECT_THROW(memory.Bytes(max, 1), std::out_of_range);
    }

#if defined(_WIN32)
    TEST(DemandPagedMemory, WindowsCommitsOnlyPagesInTheRequestedRange)
    {
        const auto page = Internal::PageSize;
        DemandPagedMemory memory{5 * page};
        auto last = memory.Bytes(4 * page, 1);
        MEMORY_BASIC_INFORMATION info{};
        ASSERT_NE(0u, VirtualQuery(last.data(), &info, sizeof(info)));
        EXPECT_EQ(MEM_COMMIT, info.State);
        const auto* base = static_cast<const std::byte*>(info.AllocationBase);
        ASSERT_NE(nullptr, base);
        ASSERT_NE(0u, VirtualQuery(base, &info, sizeof(info)));
        EXPECT_EQ(MEM_RESERVE, info.State);
        EXPECT_EQ(4 * page, info.RegionSize);

        memory.Bytes(page - 1, 2);
        ASSERT_NE(0u, VirtualQuery(base, &info, sizeof(info)));
        EXPECT_EQ(MEM_COMMIT, info.State);
        EXPECT_EQ(2 * page, info.RegionSize);
        ASSERT_NE(0u, VirtualQuery(base + 2 * page, &info, sizeof(info)));
        EXPECT_EQ(MEM_RESERVE, info.State);
        EXPECT_EQ(2 * page, info.RegionSize);
    }
#elif defined(__linux__)
    TEST(DemandPagedMemory, LinuxSuppliesPhysicalPagesOnFirstAccess)
    {
        const auto page = Internal::PageSize;
        DemandPagedMemory memory{3 * page};
        auto bytes = memory.Bytes(0, 3 * page);
        unsigned char resident[3]{};
        ASSERT_EQ(0, mincore(bytes.data(), bytes.size(), resident));
        for (const auto entry : resident)
        {
            EXPECT_EQ(0, entry & 1);
        }

        volatile std::byte* access = bytes.data();
        access[2 * page] = std::byte{42};
        ASSERT_EQ(0, mincore(bytes.data(), bytes.size(), resident));
        EXPECT_EQ(1, resident[2] & 1);
    }
#endif

    TEST(DynamicMemory, ReleasesOnlyEmptyPagesAndReusesAddresses)
    {
        const auto page = Internal::PageSize;
        DynamicMemory memory{page + 1};
        std::byte* address = nullptr;
        memory.Access(page - 1, 2, [&](auto bytes) {
            address = bytes.data();
            *address = std::byte{1};
            auto& last = bytes[1];
            last = std::byte{2};
            EXPECT_THROW(memory.Access(0, 1, [](auto) {}), std::logic_error);
        });
        memory.Access(page, 1, [](auto bytes) { bytes[0] = std::byte{}; });
    #if defined(_WIN32)
        MEMORY_BASIC_INFORMATION info{};
        ASSERT_NE(0u, VirtualQuery(address + 1, &info, sizeof(info)));
        EXPECT_EQ(MEM_RESERVE, info.State);
    #elif defined(__linux__)
        unsigned char resident{};
        ASSERT_EQ(0, mincore(address + 1, page, &resident));
        EXPECT_EQ(0, resident & 1);
    #endif
        memory.Access(page - 1, 2, [&](auto bytes) {
            EXPECT_EQ(address, bytes.data());
            EXPECT_EQ(std::byte{1}, bytes[0]);
            EXPECT_EQ(std::byte{}, bytes[1]);
        });
        EXPECT_THROW(memory.Access(page, 2, [](auto) {}), std::out_of_range);
    }

    TEST(DynamicMemory, FileGrowsPersistsAndTruncatesAcrossZeroGaps)
    {
        const auto last = 3 * Internal::PageSize;
        const auto path = std::filesystem::temp_directory_path() /
            ("dynamic-memory-" + std::to_string(std::random_device{}()));
        {
            DynamicMemory memory{last + 1, path};
            memory.Access(last, 1, [](auto bytes) { EXPECT_EQ(std::byte{}, bytes[0]); });
            EXPECT_EQ(0u, std::filesystem::file_size(path));
            memory.Access(1, 1, [](auto bytes) { bytes[0] = std::byte{1}; });
            memory.Access(last, 1, [](auto bytes) { *bytes.data() = std::byte{42}; });
            EXPECT_EQ(last + 1, std::filesystem::file_size(path));
        }
        {
            DynamicMemory memory{last + 1, path};
            memory.Access(last - 1, 2, [](auto bytes) {
                EXPECT_EQ(std::byte{}, bytes[0]);
                EXPECT_EQ(std::byte{42}, bytes[1]);
                bytes[1] = std::byte{};
            });
            EXPECT_EQ(2u, std::filesystem::file_size(path));
            memory.Access(1, 1, [](auto bytes) {
                EXPECT_EQ(std::byte{1}, bytes[0]);
                bytes[0] = std::byte{};
            });
            EXPECT_EQ(0u, std::filesystem::file_size(path));
        }
        // Import a padded file and clear an interior byte before clearing the last value.
        std::filesystem::resize_file(path, last);
        {
            DynamicMemory memory{last + 1, path};
            memory.Access(0, 3, [](auto bytes) { bytes[0] = bytes[2] = std::byte{1}; });
            memory.Access(0, 1, [](auto bytes) { bytes[0] = std::byte{}; });
            memory.Access(2, 1, [](auto bytes) {
                EXPECT_EQ(std::byte{1}, bytes[0]);
                bytes[0] = std::byte{};
            });
        }
        EXPECT_EQ(0u, std::filesystem::file_size(path));
        std::filesystem::remove(path);
    }
}
