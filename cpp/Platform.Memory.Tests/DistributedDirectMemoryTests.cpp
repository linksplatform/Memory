#include <DistributedDirectMemory.h>
#include <HeapResizableDirectMemory.h>
#include <TemporaryFileMappedResizableDirectMemory.h>
#include <gtest/gtest.h>

#include <array>
#include <cstdlib>
#include <filesystem>
#include <ranges>
#include <stdexcept>
#include <vector>

namespace Platform::Memory::Tests
{
    namespace
    {
        using HeapArray = DistributedDirectMemory<int, HeapResizableDirectMemory>;

        auto HeapFactory(std::size_t)
        {
            return std::make_unique<HeapResizableDirectMemory>();
        }

        class SegmentDirectories
        {
        public:
            SegmentDirectories()
            {
                TemporaryFileMappedResizableDirectMemory temporary;
                const auto first = std::getenv("PLATFORM_MEMORY_SEGMENT_ROOT_A");
                const auto second = std::getenv("PLATFORM_MEMORY_SEGMENT_ROOT_B");
                const auto name = temporary.Path.filename().string() + "-segments";
                Paths = {(first ? std::filesystem::path(first) : temporary.Path.parent_path()) / (name + "-first"),
                    (second ? std::filesystem::path(second) : temporary.Path.parent_path()) / (name + "-second")};
            }

            ~SegmentDirectories()
            {
                std::error_code error;
                for (const auto& path : Paths)
                {
                    std::filesystem::remove_all(path, error);
                }
            }

            std::vector<std::filesystem::path> Paths;
        };
    }

    TEST(DistributedDirectMemory, GrowsAndVisitsTypedChunksInBothDirections)
    {
        EXPECT_THROW(HeapArray(0, HeapFactory), std::invalid_argument);
        EXPECT_EQ((std::pair<std::size_t, std::size_t>{2, 1}), HeapArray::Locate(7, 3));
        HeapArray memory(3, HeapFactory);
        EXPECT_TRUE(memory.IsEmpty());
        memory.GrowFrom(std::array{0, 1, 2, 3, 4, 5, 6});
        ASSERT_EQ(3u, memory.SegmentCount());
        EXPECT_TRUE(std::ranges::equal(memory.Chunk(1), std::array{3, 4, 5}));
        EXPECT_EQ(nullptr, memory.Get(7));
        EXPECT_THROW(memory[7], std::out_of_range);

        memory.GrowFilled(2, 9);
        memory.GrowWith(1, [](std::size_t index) { return static_cast<int>(index) - 1; });
        memory.Push(10);
        EXPECT_TRUE(std::ranges::equal(memory.Elements(), std::array{0, 1, 2, 3, 4, 5, 6, 9, 9, 8, 10}));
        for (auto& element : memory.Elements() | std::views::reverse)
        {
            ++element;
        }
        memory[0] = 100;
        *memory.Get(10) = 200;
        EXPECT_EQ(200, (std::as_const(memory).Elements() | std::views::reverse).front());
        EXPECT_EQ(100, (std::as_const(memory).Chunks() | std::views::reverse).back()[0]);
        memory.GrowZeroed(2);
        EXPECT_TRUE(std::ranges::equal(memory.Elements() | std::views::reverse | std::views::take(2), std::array{0, 0}));
        EXPECT_THROW(memory.Shrink(14), std::out_of_range);
        memory.Shrink(5);
        EXPECT_EQ(3u, memory.SegmentCount());
        memory.Truncate(100);
        EXPECT_EQ(8u, memory.Length());
        memory.Clear();
        EXPECT_TRUE(memory.IsEmpty());
        EXPECT_EQ(0u, memory.SegmentCount());
    }

    TEST(DistributedDirectMemory, KeepsCompletedChunksWhenAFactoryOrInitializerFails)
    {
        HeapArray memory(2, [](std::size_t index)
        {
            if (index == 2)
            {
                throw std::runtime_error("Missing storage.");
            }
            return HeapFactory(index);
        });
        EXPECT_THROW(memory.GrowFilled(5, 7), std::runtime_error);
        EXPECT_TRUE(std::ranges::equal(memory.Elements(), std::array{7, 7, 7, 7}));
        EXPECT_EQ(2u, memory.SegmentCount());
        memory.SetFactory(HeapFactory);
        memory.Push(11);
        EXPECT_EQ(11, memory[4]);

        memory.Truncate(1);
        EXPECT_THROW(memory.GrowSegments(4, [&](std::span<int> chunk, std::size_t offset)
        {
            std::ranges::fill(chunk, 42);
            if (offset > 0)
            {
                memory.Clear();
            }
        }), std::logic_error);
        EXPECT_TRUE(std::ranges::equal(memory.Elements(), std::array{7, 42}));
        EXPECT_EQ(1u, memory.SegmentCount());
        memory.Push(19);
        EXPECT_TRUE(std::ranges::equal(memory.Elements(), std::array{7, 42, 19}));
    }

    TEST(DistributedDirectMemory, RejectsNonemptyFactorySegmentsAndFailedBackingReservations)
    {
        HeapArray invalid(2, [](std::size_t index)
        {
            auto segment = HeapFactory(index);
            segment->Resize(sizeof(int));
            return segment;
        });
        EXPECT_THROW(invalid.Push(7), std::invalid_argument);
        EXPECT_TRUE(invalid.IsEmpty());
        EXPECT_EQ(0u, invalid.SegmentCount());

        struct FixedSegment
        {
            std::array<int, 2> Values{};
            std::size_t Used = 0;
            void* Pointer() { return Values.data(); }
            const void* Pointer() const { return Values.data(); }
            std::size_t UsedCapacity() const { return Used; }
            void Reserve(std::size_t additional)
            {
                if (additional > sizeof(Values) - Used)
                {
                    throw std::length_error("The segment has a fixed reservation.");
                }
            }
            void Resize(std::size_t size) { Used = size; }
        };
        DistributedDirectMemory<int, FixedSegment> fixedSize(3, [](std::size_t) { return std::make_unique<FixedSegment>(); });
        EXPECT_THROW(fixedSize.GrowZeroed(3), std::length_error);
        EXPECT_EQ(0u, fixedSize.SegmentCount());
        fixedSize.Push(42);
        EXPECT_EQ(42, fixedSize[0]);
        fixedSize.GrowFrom(fixedSize.Chunk(0));
        EXPECT_EQ(42, fixedSize[1]);
    }

    TEST(DistributedDirectMemory, CopiesBooleanElementsAcrossSegments)
    {
        DistributedDirectMemory<bool, HeapResizableDirectMemory> memory(3, HeapFactory);
        memory.GrowFrom(std::array{true, false});
        memory.GrowFrom(memory.Chunk(0));
        EXPECT_TRUE(std::ranges::equal(memory.Elements(), std::array{true, false, true, false}));
    }

    TEST(DistributedDirectMemory, AdoptsExistingSegmentsAndCopiesAnAliasAcrossRemap)
    {
        using MappedArray = DistributedDirectMemory<int, TemporaryFileMappedResizableDirectMemory>;
        const auto factory = [](std::size_t) { return std::make_unique<TemporaryFileMappedResizableDirectMemory>(); };
        MappedArray memory(5, factory);
        memory.GrowFrom(std::array{2, 4, 8});
        memory.WithSegment(0, [](auto& segment) { segment.ShrinkToFit(); });
        memory.GrowFrom(memory.Chunk(0));
        EXPECT_TRUE(std::ranges::equal(memory.Elements(), std::array{2, 4, 8, 2, 4, 8}));

        auto [segments, savedFactory] = std::move(memory).IntoParts();
        segments.push_back(factory(2));
        segments.push_back(factory(3));
        auto reopened = MappedArray::FromSegments(5, std::move(segments), std::move(savedFactory));
        EXPECT_EQ(2u, reopened.SegmentCount());
        EXPECT_TRUE(std::ranges::equal(reopened.Elements(), std::array{2, 4, 8, 2, 4, 8}));
        reopened.Push(16);
        EXPECT_EQ(16, reopened[6]);

        HeapArray::Segments invalid;
        invalid.push_back(HeapFactory(0));
        invalid.push_back(HeapFactory(1));
        invalid[0]->Resize(sizeof(int));
        invalid[1]->Resize(sizeof(int));
        EXPECT_THROW(HeapArray::FromSegments(2, std::move(invalid), HeapFactory), std::invalid_argument);
    }

    TEST(DistributedDirectMemory, RejectsReadOnlyMappingsBeforeExposingWritableElements)
    {
        SegmentDirectories directories;
        using FileArray = DistributedDirectMemory<int>;
        {
            auto memory = FileArray::CreateFileBacked(2, directories.Paths, "input");
            memory.Push(42);
        }
        const auto path = directories.Paths[0] / "input_segment_00000000.dat";
        FileArray::Segments segments;
        segments.push_back(std::make_unique<FileMappedResizableDirectMemory>(path.string(), FileAccess::Read));
        const auto factory = [&](std::size_t)
        {
            return std::make_unique<FileMappedResizableDirectMemory>(path.string(), FileAccess::Read);
        };
        EXPECT_THROW(FileArray::FromSegments(2, std::move(segments), factory), std::invalid_argument);
    }

    TEST(DistributedDirectMemory, PlacesFilesRoundRobinAndReopensTheirExactLengths)
    {
        SegmentDirectories directories;
        const auto& paths = directories.Paths;
        const auto page = FileMappedResizableDirectMemory::MinimumCapacity;
        const auto perFile = page / sizeof(int);
        using FileArray = DistributedDirectMemory<int>;
        {
            auto memory = FileArray::CreateFileBacked(perFile, paths, "sample");
            memory.GrowFilled(perFile * 2 + 5, 7);
            memory[perFile] = 42;
            ASSERT_EQ(3u, memory.SegmentCount());
            EXPECT_EQ(paths[0] / "sample_segment_00000000.dat", memory.GetSegment(0).Path);
            EXPECT_EQ(paths[1] / "sample_segment_00000001.dat", memory.GetSegment(1).Path);
            EXPECT_EQ(paths[0] / "sample_segment_00000002.dat", memory.GetSegment(2).Path);
            memory.Truncate(perFile + 5);
        }
        EXPECT_EQ(page, std::filesystem::file_size(paths[0] / "sample_segment_00000000.dat"));
        EXPECT_EQ(5 * sizeof(int), std::filesystem::file_size(paths[1] / "sample_segment_00000001.dat"));
        EXPECT_EQ(0u, std::filesystem::file_size(paths[0] / "sample_segment_00000002.dat"));
        EXPECT_THROW(FileArray::OpenFiles(perFile, paths, "sample", perFile + 4), std::runtime_error);

        auto reopened = FileArray::OpenFiles(perFile, paths, "sample", perFile + 5);
        EXPECT_EQ(42, reopened[perFile]);
        EXPECT_TRUE(std::ranges::all_of(reopened.Elements() | std::views::take(perFile),
            [](int value) { return value == 7; }));
        reopened.GrowZeroed(perFile);
        EXPECT_TRUE(std::ranges::all_of(reopened.Elements() | std::views::drop(perFile + 5),
            [](int value) { return value == 0; }));
    }
}
