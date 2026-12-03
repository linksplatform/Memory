#include <cstddef>
#include <filesystem>
#include <limits>
#include <stdexcept>
#include <utility>

#include <gtest/gtest.h>
#include <TemporaryFileMappedResizableDirectMemory.h>

namespace Platform::Memory::Tests
{
    TEST(TemporaryFileMappedResizableDirectMemory, ReportsInitialCapacity)
    {
        TemporaryFileMappedResizableDirectMemory temporary;
        IResizableDirectMemory& memory = temporary;

        EXPECT_NE(memory.Pointer(), nullptr);
        EXPECT_EQ(memory.ReservedCapacity(), temporary.MinimumCapacity);
        EXPECT_EQ(memory.UsedCapacity(), 0u);
        EXPECT_EQ(memory.Size(), 0u);
    }

    TEST(TemporaryFileMappedResizableDirectMemory, ResizingPreservesUsedBytes)
    {
        const auto page = TemporaryFileMappedResizableDirectMemory::MinimumCapacity;
        TemporaryFileMappedResizableDirectMemory temporary(page + 1);
        IResizableDirectMemory& memory = temporary;

        ASSERT_EQ(memory.ReservedCapacity(), 2 * page);
        memory.UsedCapacity(page + 1);
        ASSERT_NE(memory.Pointer(), nullptr);
        static_cast<std::byte*>(memory.Pointer())[page] = std::byte{42};

        memory.ReservedCapacity(3 * page);
        EXPECT_EQ(memory.ReservedCapacity(), 3 * page);
        EXPECT_EQ(memory.UsedCapacity(), page + 1);
        ASSERT_NE(memory.Pointer(), nullptr);
        EXPECT_EQ(static_cast<const std::byte*>(memory.Pointer())[page], std::byte{42});

        EXPECT_THROW(memory.ReservedCapacity(page), std::invalid_argument);
        memory.UsedCapacity(page);
        memory.ReservedCapacity(page);
        EXPECT_EQ(memory.ReservedCapacity(), page);
        EXPECT_EQ(memory.Size(), page);
    }

    TEST(TemporaryFileMappedResizableDirectMemory, CreatesDistinctFilesInTheTemporaryDirectory)
    {
        TemporaryFileMappedResizableDirectMemory other;
        std::filesystem::path path;
        {
            TemporaryFileMappedResizableDirectMemory memory;
            path = memory.Path;

            EXPECT_TRUE(path.is_absolute());
            EXPECT_TRUE(std::filesystem::equivalent(path.parent_path(), std::filesystem::temp_directory_path()));
            EXPECT_NE(path, other.Path);
            EXPECT_EQ(std::filesystem::file_size(path), memory.ReservedCapacity());
        #if !defined(_WIN32)
            const auto permissions = std::filesystem::status(path).permissions();
            EXPECT_EQ(permissions & (std::filesystem::perms::group_all | std::filesystem::perms::others_all),
                      std::filesystem::perms::none);
        #endif
        }
        EXPECT_FALSE(std::filesystem::exists(path));
        EXPECT_TRUE(std::filesystem::exists(other.Path));
    }

    TEST(TemporaryFileMappedResizableDirectMemory, ClosesAtUsedCapacityAndDeletesItsFileAfterMove)
    {
        const auto openTemporaryMapping = []() -> FileMappedResizableDirectMemory
        {
            TemporaryFileMappedResizableDirectMemory memory;
            memory.UsedCapacity(1);
            return FileMappedResizableDirectMemory(std::move(memory));
        };

        std::filesystem::path path;
        {
            auto memory = openTemporaryMapping();
            path = memory.Path;
            EXPECT_TRUE(std::filesystem::exists(path));
            memory.Close();
            EXPECT_EQ(std::filesystem::file_size(path), 1u);
        }
        EXPECT_FALSE(std::filesystem::exists(path));
    }

    TEST(TemporaryFileMappedResizableDirectMemory, RejectsCapacityThatCannotBeRoundedUp)
    {
        EXPECT_THROW(TemporaryFileMappedResizableDirectMemory{(std::numeric_limits<std::size_t>::max)()},
                     std::length_error);
    }

    TEST(TemporaryFileMappedResizableDirectMemory, DestructionIsSilent)
    {
        testing::internal::CaptureStdout();
        {
            TemporaryFileMappedResizableDirectMemory memory;
        }
        EXPECT_TRUE(testing::internal::GetCapturedStdout().empty());
    }
}
