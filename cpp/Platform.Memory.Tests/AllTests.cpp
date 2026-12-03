#include <gtest/gtest.h>
#include <Platform.Memory.h>
#include "HeapResizableDirectMemoryTests.cpp"
#include "TemporaryFileMappedResizableDirectMemoryTests.cpp"
#include "ArrayMemoryTests.cpp"
#include "ConceptsTests.cpp"

namespace Platform::Memory::Tests
{
    class TestResizableMemory final : public ResizableDirectMemoryBase<TestResizableMemory>
    {
        friend ResizableDirectMemoryBase<TestResizableMemory>;
        void OnReservedCapacityChanged(capacity_t, capacity_t) {}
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

    const std::size_t* PageSizeFromOtherTranslationUnit()
    {
        return &Internal::PageSize;
    }
}
