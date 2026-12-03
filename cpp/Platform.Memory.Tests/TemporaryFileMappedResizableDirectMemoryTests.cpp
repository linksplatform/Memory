#include <cstddef>
#include <filesystem>
#include <limits>
#include <stdexcept>
#include <string>
#include <utility>

#include <gtest/gtest.h>
#include <TemporaryFileMappedResizableDirectMemory.h>

namespace Platform::Memory::Tests
{
    // Opts in to IResizableDirectMemory so the tests below also check the interface overrides.
    using DynamicTemporaryMemory = BasicTemporaryFileMappedResizableDirectMemory<IResizableDirectMemory>;

    TEST(TemporaryFileMappedResizableDirectMemory, ReportsInitialCapacity)
    {
        DynamicTemporaryMemory temporary;
        IResizableDirectMemory& memory = temporary;

        EXPECT_NE(memory.Pointer(), nullptr);
        EXPECT_EQ(memory.ReservedCapacity(), temporary.MinimumCapacity);
        EXPECT_EQ(memory.UsedCapacity(), 0u);
        EXPECT_EQ(memory.Size(), 0u);
    }

    TEST(TemporaryFileMappedResizableDirectMemory, ResizingPreservesUsedBytes)
    {
        const auto page = TemporaryFileMappedResizableDirectMemory::MinimumCapacity;
        DynamicTemporaryMemory temporary(page + 1);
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

    TEST(TemporaryFileMappedResizableDirectMemory, ReserveUsesGrowthStepThroughInterface)
    {
        DynamicTemporaryMemory temporary;
        temporary.GrowthStep(4);
        IResizableDirectMemory& memory = temporary;
        memory.UsedCapacity(3);
        memory.ReservedCapacity(9);
        ASSERT_EQ(9u, memory.ReservedCapacity());
        static_cast<std::byte*>(memory.Pointer())[2] = std::byte{42};

        memory.Reserve(15);

        ASSERT_EQ(21u, memory.ReservedCapacity());
        EXPECT_EQ(3u, memory.UsedCapacity());
        EXPECT_EQ(21u, std::filesystem::file_size(temporary.Path));
        EXPECT_EQ(std::byte{42}, static_cast<std::byte*>(memory.Pointer())[2]);
        temporary.Close();
        EXPECT_EQ(3u, std::filesystem::file_size(temporary.Path));

        FileMappedResizableDirectMemory file(temporary.Path.string());
        ASSERT_EQ(3u, file.UsedCapacity());
        const auto initial = file.ReservedCapacity();
        file.GrowthStep(4);
        file.Reserve(initial - file.UsedCapacity() + 1);
        EXPECT_EQ(initial + 4, file.ReservedCapacity());
        EXPECT_EQ(initial + 4, std::filesystem::file_size(temporary.Path));
        EXPECT_EQ(std::byte{42}, static_cast<std::byte*>(file.Pointer())[2]);
        file.Close();
        EXPECT_EQ(3u, std::filesystem::file_size(temporary.Path));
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
            memory.GrowthStep(7);
            memory.UsedCapacity(1);
            return FileMappedResizableDirectMemory(std::move(memory));
        };

        std::filesystem::path path;
        {
            auto memory = openTemporaryMapping();
            path = memory.Path;
            EXPECT_EQ(7u, memory.GrowthStep());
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

    TEST(TemporaryFileMappedResizableDirectMemory, DescribesItselfWithObjectName)
    {
        TemporaryFileMappedResizableDirectMemory temporary;
        const FileMappedResizableDirectMemory& memory = temporary;
        EXPECT_EQ("Temporary file stored memory block at '" + temporary.Path.string() + "' path.", memory.ObjectName());

        // After a move the object is a plain FileMappedResizableDirectMemory with the C# file text,
        // and errors about it include that description.
        FileMappedResizableDirectMemory moved(std::move(temporary));
        const auto expected = "File stored memory block at '" + moved.Path.string() + "' path.";
        EXPECT_EQ(expected, moved.ObjectName());
        moved.Close();
        try
        {
            moved.ReservedCapacity(2 * moved.ReservedCapacity());
            ADD_FAILURE() << "Resizing a closed mapped file must throw";
        }
        catch (const std::logic_error& error)
        {
            EXPECT_NE(std::string(error.what()).find(expected), std::string::npos) << error.what();
        }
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
