#include <algorithm>
#include <cstdlib>

namespace Platform::Memory::Tests
{
    std::byte GetLastByte(const HeapResizableDirectMemory& heapMemory)
    {
        auto pointer1 = heapMemory.Pointer();
        return *((std::byte*)pointer1 + heapMemory.ReservedCapacity() - 1);
    }

    std::byte GetLastByteByCopy(HeapResizableDirectMemory heapMemory)
    {
        auto pointer1 = heapMemory.Pointer();
        return *((std::byte*)pointer1 + heapMemory.ReservedCapacity() - 1);
    }

    TEST(HeapResizableDirectMemory, DestroysAllocatedMemory)
    {
        HeapResizableDirectMemory heapMemory{4096};
        ASSERT_NE(heapMemory.Pointer(), nullptr);
        heapMemory.UsedCapacity(1);
        *static_cast<std::byte*>(heapMemory.Pointer()) = std::byte{42};
    }

    TEST(HeapResizableDirectMemory, CorrectMemoryReallocation)
    {
        auto heapMemory = HeapResizableDirectMemory();
        ASSERT_GT(heapMemory.ReservedCapacity(), 0u);
        ASSERT_NE(heapMemory.Pointer(), nullptr);
        auto value1 = GetLastByte(heapMemory);
        heapMemory.ReservedCapacity(heapMemory.ReservedCapacity() * 2);
        auto value2 = GetLastByteByCopy(heapMemory);
        ASSERT_EQ(value1, value2);
        ASSERT_EQ(std::byte{0}, value1);

        ASSERT_NE(&value1, &value2);
    }

    bool IsFilledWith(const std::byte* pointer, std::size_t size, std::byte value)
    {
        return std::all_of(pointer, pointer + size, [value](auto byte) { return byte == value; });
    }

    class BoundedHeapResize : public testing::Test
    {
    protected:
        void SetUp() override
        {
            if (std::getenv("PLATFORM_MEMORY_TEST_BOUNDED_ALLOCATOR") == nullptr)
            {
                GTEST_SKIP() << "Requires ASan with max_allocation_size_mb=64 and allocator_may_return_null=1.";
            }
        }
    };

    TEST_F(BoundedHeapResize, ShrinkPreservesRetainedBytes)
    {
        for (const auto usedCapacity : {0u, 1024u})
        {
            SCOPED_TRACE(usedCapacity);
            HeapResizableDirectMemory memory{4096};
            memory.UsedCapacity(usedCapacity);
            std::fill_n(static_cast<std::byte*>(memory.Pointer()), 1024, std::byte{0x5a});

            memory.ReservedCapacity(1024);

            ASSERT_EQ(1024u, memory.ReservedCapacity());
            EXPECT_EQ(usedCapacity, memory.UsedCapacity());
            EXPECT_TRUE(IsFilledWith(static_cast<std::byte*>(memory.Pointer()), 1024, std::byte{0x5a}));
        }
    }

    TEST(HeapResizableDirectMemory, GrowthClearsOnlyNewBytes)
    {
        HeapResizableDirectMemory memory{4096};
        const auto originalCapacity = memory.ReservedCapacity();
        memory.UsedCapacity(1);
        std::fill_n(static_cast<std::byte*>(memory.Pointer()), originalCapacity, std::byte{0x5a});

        memory.ReservedCapacity(originalCapacity * 2);

        ASSERT_EQ(originalCapacity * 2, memory.ReservedCapacity());
        EXPECT_EQ(1u, memory.UsedCapacity());
        const auto* pointer = static_cast<std::byte*>(memory.Pointer());
        EXPECT_TRUE(IsFilledWith(pointer, originalCapacity, std::byte{0x5a}));
        EXPECT_TRUE(IsFilledWith(pointer + originalCapacity, originalCapacity, std::byte{0}));
    }

    TEST(HeapResizableDirectMemory, EqualCapacityKeepsPointerAndContents)
    {
        HeapResizableDirectMemory memory{4096};
        const auto originalCapacity = memory.ReservedCapacity();
        auto* pointer = static_cast<std::byte*>(memory.Pointer());
        memory.UsedCapacity(1);
        *pointer = std::byte{0x5a};

        memory.ReservedCapacity(originalCapacity);

        EXPECT_EQ(pointer, memory.Pointer());
        EXPECT_EQ(originalCapacity, memory.ReservedCapacity());
        EXPECT_EQ(1u, memory.UsedCapacity());
        EXPECT_EQ(std::byte{0x5a}, *static_cast<std::byte*>(memory.Pointer()));
    }

    TEST(HeapResizableDirectMemory, ShrinkBelowUsedCapacityKeepsOriginalAllocation)
    {
        HeapResizableDirectMemory memory{4096};
        const auto originalCapacity = memory.ReservedCapacity();
        auto* pointer = static_cast<std::byte*>(memory.Pointer());
        memory.UsedCapacity(1025);
        pointer[1024] = std::byte{0x5a};

        EXPECT_THROW(memory.ReservedCapacity(1024), std::invalid_argument);

        EXPECT_EQ(pointer, memory.Pointer());
        EXPECT_EQ(originalCapacity, memory.ReservedCapacity());
        EXPECT_EQ(1025u, memory.UsedCapacity());
        EXPECT_EQ(std::byte{0x5a}, static_cast<std::byte*>(memory.Pointer())[1024]);
    }

    TEST_F(BoundedHeapResize, ZeroReservationCanGrowAgain)
    {
        HeapResizableDirectMemory memory{4096};
        *static_cast<std::byte*>(memory.Pointer()) = std::byte{0x5a};

        memory.ReservedCapacity(0);

        EXPECT_EQ(nullptr, memory.Pointer());
        EXPECT_EQ(0u, memory.ReservedCapacity());
        EXPECT_EQ(0u, memory.UsedCapacity());

        memory.ReservedCapacity(1024);

        ASSERT_EQ(1024u, memory.ReservedCapacity());
        EXPECT_TRUE(IsFilledWith(static_cast<std::byte*>(memory.Pointer()), 1024, std::byte{0}));
    }

    TEST_F(BoundedHeapResize, AllocationFailureKeepsOriginalAllocation)
    {
        HeapResizableDirectMemory memory{4096};
        const auto originalCapacity = memory.ReservedCapacity();
        auto* pointer = static_cast<std::byte*>(memory.Pointer());
        memory.UsedCapacity(1);
        *pointer = std::byte{0x5a};

        ASSERT_THROW(memory.ReservedCapacity(128 * 1024 * 1024), std::bad_alloc);

        ASSERT_EQ(pointer, memory.Pointer());
        EXPECT_EQ(originalCapacity, memory.ReservedCapacity());
        EXPECT_EQ(1u, memory.UsedCapacity());
        EXPECT_EQ(std::byte{0x5a}, *pointer);
    }
}
