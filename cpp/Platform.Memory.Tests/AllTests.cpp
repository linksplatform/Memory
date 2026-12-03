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
        }

    public:
        bool FailResize = false;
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
