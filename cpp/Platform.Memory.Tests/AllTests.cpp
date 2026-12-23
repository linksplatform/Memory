#include <limits>

#include <gtest/gtest.h>
#include <Platform.Memory.h>
#include <cstddef>
#include <stdexcept>
#include <utility>
#include <vector>
#include "HeapResizableDirectMemoryTests.cpp"
#include "FixedDirectMemoryTests.cpp"
#include "VirtualResizableDirectMemoryTests.cpp"
#include "TemporaryFileMappedResizableDirectMemoryTests.cpp"
#include "ArrayMemoryTests.cpp"
#include "ConceptsTests.cpp"
#include "DistributedDirectMemoryTests.cpp"

namespace Platform::Memory::Tests
{
    class TestResizableMemory final
        : public ResizableDirectMemoryBase<TestResizableMemory, ResizableDirectMemoryNotifications>
    {
        friend ResizableDirectMemoryBase<TestResizableMemory, ResizableDirectMemoryNotifications>;

        void OnReservedCapacityChanged(capacity_t, capacity_t)
        {
            if (FailResize)
            {
                if (FailedResizePointer)
                {
                    Pointer() = FailedResizePointer;
                }
                throw std::runtime_error("Simulated storage resize failure.");
            }
            ++Resizes;
        }

    public:
        bool FailResize = false;
        int Resizes = 0;
        void* FailedResizePointer = nullptr;
    };

    TEST(ResizableDirectMemoryBase, RejectsInvalidCapacities)
    {
        TestResizableMemory memory;
        memory.ReservedCapacity(8);
        memory.UsedCapacity(8);

        EXPECT_THROW(memory.ReservedCapacity(7), std::invalid_argument);
        EXPECT_THROW(memory.UsedCapacity(9), std::invalid_argument);
        EXPECT_EQ(8u, memory.ReservedCapacity());
        EXPECT_EQ(8u, memory.UsedCapacity());
    }

    TEST(ResizableDirectMemoryBase, ResizeCommitsSizeAndReservationBeforeNotifying)
    {
        TestResizableMemory memory;
        memory.Resize(3);
        memory.GrowthStep(4);
        std::vector<std::pair<std::size_t, std::size_t>> changes;
        memory.SetCapacityChangedCallback([&](std::size_t, std::size_t reserved)
        {
            changes.emplace_back(memory.Size(), reserved);
        });

        memory.FailResize = true;
        EXPECT_THROW(memory.Resize(8), std::runtime_error);
        EXPECT_EQ(3u, memory.Size());
        EXPECT_EQ(3u, memory.ReservedCapacity());
        EXPECT_TRUE(changes.empty());

        memory.FailResize = false;
        memory.Resize(8);
        EXPECT_EQ(8u, memory.Size());
        EXPECT_EQ(11u, memory.ReservedCapacity());
        memory.Resize(3);
        EXPECT_EQ(11u, memory.ReservedCapacity());
        memory.ShrinkToFit();
        memory.ShrinkToFit();

        EXPECT_EQ(3u, memory.ReservedCapacity());
        EXPECT_EQ(3, memory.Resizes);
        const std::vector<std::pair<std::size_t, std::size_t>> expected{{8, 11}, {3, 3}};
        EXPECT_EQ(expected, changes);
    }

    TEST(ResizableDirectMemoryBase, ShrinkToFitReleasesSpareCapacityThroughTheInterface)
    {
        BasicTemporaryFileMappedResizableDirectMemory<IResizableDirectMemory> backing;
        IResizableDirectMemory& memory = backing;
        memory.ShrinkToFit();
        ASSERT_EQ(0u, memory.ReservedCapacity());
        backing.GrowthStep(4);
        memory.Resize(3);
        auto* pointer = static_cast<std::byte*>(memory.Pointer());
        pointer[2] = std::byte{42};

        memory.Reserve(2);
        EXPECT_EQ(8u, memory.ReservedCapacity());
        EXPECT_EQ(3u, memory.Size());
        memory.ShrinkToFit();
        EXPECT_EQ(3u, memory.ReservedCapacity());
        EXPECT_EQ(std::byte{42}, static_cast<std::byte*>(memory.Pointer())[2]);
    }

    TEST(ResizableDirectMemoryBase, ReserveUsesSpareCapacityAndDefaultsToExactGrowth)
    {
        TestResizableMemory memory;
        memory.ReservedCapacity(9);
        memory.UsedCapacity(3);
        EXPECT_EQ(1u, memory.GrowthStep());

        memory.Reserve(0);
        memory.Reserve(6);
        EXPECT_EQ(9u, memory.ReservedCapacity());
        EXPECT_EQ(1, memory.Resizes);

        memory.Reserve(7);
        EXPECT_EQ(10u, memory.ReservedCapacity());
        EXPECT_EQ(3u, memory.UsedCapacity());
        EXPECT_EQ(2, memory.Resizes);
    }

    TEST(ResizableDirectMemoryBase, InvalidGrowthRequestsDoNotResize)
    {
        constexpr auto max = (std::numeric_limits<std::size_t>::max)();
        TestResizableMemory memory;
        memory.ReservedCapacity(9);
        memory.UsedCapacity(3);
        memory.GrowthStep(max);

        EXPECT_THROW(memory.GrowthStep(0), std::invalid_argument);
        EXPECT_THROW(memory.Reserve(max), std::length_error);
        EXPECT_THROW(memory.Reserve(7), std::length_error);

        EXPECT_EQ(max, memory.GrowthStep());
        EXPECT_EQ(9u, memory.ReservedCapacity());
        EXPECT_EQ(3u, memory.UsedCapacity());
        EXPECT_EQ(1, memory.Resizes);
    }

    TEST(ResizableDirectMemoryBase, NotifiesForAnInPlaceResizeAndAllowsCallbackRemoval)
    {
        TestResizableMemory memory;
        memory.SetPointerChangedCallback([](void*, void*) { ADD_FAILURE() << "The address did not change."; });
        int changes = 0;
        memory.SetCapacityChangedCallback([&](std::size_t oldCapacity, std::size_t newCapacity)
        {
            EXPECT_EQ(0u, oldCapacity);
            EXPECT_EQ(8u, newCapacity);
            EXPECT_EQ(newCapacity, memory.ReservedCapacity());
            memory.SetCapacityChangedCallback({});
            ++changes;
        });

        memory.FailResize = true;
        EXPECT_THROW(memory.ReservedCapacity(8), std::runtime_error);
        EXPECT_EQ(0u, memory.ReservedCapacity());
        EXPECT_EQ(0, changes);

        memory.FailResize = false;
        memory.ReservedCapacity(8);
        memory.ReservedCapacity(16);
        EXPECT_EQ(1, changes);
    }

    TEST(ResizableDirectMemoryBase, NotifiesWhenAFailedResizeMovesThePointer)
    {
        TestResizableMemory memory;
        std::byte restored[2]{};
        std::vector<std::pair<void*, void*>> pointers;
        memory.SetPointerChangedCallback([&](void* oldPointer, void* newPointer)
        {
            EXPECT_EQ(0u, memory.ReservedCapacity());
            pointers.emplace_back(oldPointer, newPointer);
        });
        memory.SetCapacityChangedCallback([](std::size_t, std::size_t) { ADD_FAILURE() << "The resize failed."; });

        memory.FailResize = true;
        memory.FailedResizePointer = &restored[0];
        EXPECT_THROW(memory.ReservedCapacity(8), std::runtime_error);
        ASSERT_EQ(1u, pointers.size());
        EXPECT_EQ(nullptr, pointers[0].first);
        EXPECT_EQ(&restored[0], pointers[0].second);
        EXPECT_EQ(&restored[0], memory.Pointer());
        EXPECT_EQ(0u, memory.ReservedCapacity());

        memory.SetPointerChangedCallback([](void*, void*) { throw std::logic_error("Simulated callback failure."); });
        memory.FailedResizePointer = &restored[1];
        memory.GrowthStep(16);
        EXPECT_THROW(memory.Reserve(8), std::logic_error);
        EXPECT_EQ(&restored[1], memory.Pointer());
        EXPECT_EQ(0u, memory.ReservedCapacity());
        memory.Pointer() = nullptr;
    }

    const std::size_t* PageSizeFromOtherTranslationUnit()
    {
        return &Internal::PageSize;
    }
}
