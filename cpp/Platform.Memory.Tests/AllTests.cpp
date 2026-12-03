#include <limits>

#include <gtest/gtest.h>
#include <Platform.Memory.h>
#include "HeapResizableDirectMemoryTests.cpp"
#include "TemporaryFileMappedResizableDirectMemoryTests.cpp"
#include "ArrayMemoryTests.cpp"
#include "ConceptsTests.cpp"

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
                throw std::runtime_error("Simulated storage resize failure.");
            }
            ++Resizes;
        }

    public:
        bool FailResize = false;
        int Resizes = 0;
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

    const std::size_t* PageSizeFromOtherTranslationUnit()
    {
        return &Internal::PageSize;
    }
}
