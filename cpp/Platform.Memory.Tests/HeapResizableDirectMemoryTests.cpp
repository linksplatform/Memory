#include <utility>

namespace Platform::Memory::Tests
{
    TEST(HeapResizableDirectMemory, PreservesUsedBytesAndClearsNewCapacity)
    {
        HeapResizableDirectMemory memory;
        const auto capacity = memory.ReservedCapacity();
        memory.UsedCapacity(1);
        static_cast<std::byte*>(memory.Pointer())[0] = std::byte{42};

        memory.ReservedCapacity(2);
        EXPECT_THROW(memory.ReservedCapacity(0), std::invalid_argument);
        memory.ReservedCapacity(capacity);
        const auto data = static_cast<const std::byte*>(memory.Pointer());
        EXPECT_EQ(data[0], std::byte{42});
        EXPECT_EQ(data[2], std::byte{0});
        EXPECT_EQ(data[capacity - 1], std::byte{0});

        memory.UsedCapacity(0);
        memory.ReservedCapacity(0);
        EXPECT_EQ(memory.Pointer(), nullptr);
        memory.ReservedCapacity(2);
        EXPECT_EQ(static_cast<const std::byte*>(memory.Pointer())[0], std::byte{0});
    }

    TEST(HeapResizableDirectMemory, CopiesUsedBytesIntoIndependentStorage)
    {
        HeapResizableDirectMemory source;
        source.UsedCapacity(2);
        const auto sourceData = static_cast<std::byte*>(source.Pointer());
        sourceData[0] = std::byte{42};
        sourceData[1] = std::byte{7};

        HeapResizableDirectMemory copy(source);
        HeapResizableDirectMemory assigned;
        assigned = source;

        for (const auto* memory : {&copy, &assigned})
        {
            EXPECT_EQ(memory->ReservedCapacity(), source.ReservedCapacity());
            EXPECT_EQ(memory->UsedCapacity(), source.UsedCapacity());
            EXPECT_NE(memory->Pointer(), source.Pointer());
            const auto data = static_cast<const std::byte*>(memory->Pointer());
            EXPECT_EQ(data[0], std::byte{42});
            EXPECT_EQ(data[1], std::byte{7});
            EXPECT_EQ(data[2], std::byte{0});
        }
    }

    TEST(HeapResizableDirectMemory, MovesAllocatedStorage)
    {
        HeapResizableDirectMemory source;
        source.UsedCapacity(1);
        auto pointer = source.Pointer();
        HeapResizableDirectMemory moved(std::move(source));
        EXPECT_EQ(moved.Pointer(), pointer);
        EXPECT_EQ(source.Pointer(), nullptr);
        EXPECT_EQ(source.ReservedCapacity(), 0u);
        EXPECT_EQ(source.UsedCapacity(), 0u);

        HeapResizableDirectMemory assigned;
        assigned = std::move(moved);
        EXPECT_EQ(assigned.Pointer(), pointer);
        EXPECT_EQ(assigned.UsedCapacity(), 1u);
        EXPECT_EQ(moved.Pointer(), nullptr);
    }
}
