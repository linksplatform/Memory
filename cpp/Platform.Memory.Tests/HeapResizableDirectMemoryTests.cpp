#include <algorithm>
#include <cstdlib>
#include <format>
#include <type_traits>
#include <utility>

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

    TEST(HeapResizableDirectMemory, CallerCanInitializeNewBytesWhenZeroingIsDisabled)
    {
        ConfigurableHeapResizableDirectMemory<> memory{1, HeapMemoryInitialization::Uninitialized};
        const auto capacity = memory.ReservedCapacity();
        ASSERT_EQ(HeapResizableDirectMemory::MinimumCapacity, capacity);
        std::fill_n(static_cast<std::byte*>(memory.Pointer()), capacity, std::byte{0x5a});
        memory.UsedCapacity(capacity);

        memory.ReservedCapacity(capacity * 2);

        ASSERT_EQ(capacity * 2, memory.ReservedCapacity());
        EXPECT_EQ(capacity, memory.UsedCapacity());
        auto* bytes = static_cast<std::byte*>(memory.Pointer());
        EXPECT_TRUE(IsFilledWith(bytes, capacity, std::byte{0x5a}));
        std::fill_n(bytes + capacity, capacity, std::byte{0x7f});
        memory.UsedCapacity(capacity * 2);
        EXPECT_EQ(std::byte{0x7f}, bytes[capacity]);
    }

    TEST(HeapResizableDirectMemory, ConfigurableCopiesAndMovesUseTheSourceSetting)
    {
        ConfigurableHeapResizableDirectMemory<> source{4096, HeapMemoryInitialization::Zero};
        constexpr std::size_t growthStep = 7;
        source.GrowthStep(growthStep);
        const auto capacity = source.ReservedCapacity();
        source.UsedCapacity(1);
        *static_cast<std::byte*>(source.Pointer()) = std::byte{0x5a};
        ConfigurableHeapResizableDirectMemory<> copy{4096, HeapMemoryInitialization::Uninitialized};
        ConfigurableHeapResizableDirectMemory<> moved{4096, HeapMemoryInitialization::Uninitialized};

        copy = source;
        moved = std::move(source);

        ASSERT_EQ(capacity, copy.ReservedCapacity());
        ASSERT_EQ(capacity, moved.ReservedCapacity());
        copy.ReservedCapacity(capacity + 1);
        moved.ReservedCapacity(capacity + 1);
        for (const auto* memory : {&copy, &moved})
        {
            EXPECT_EQ(growthStep, memory->GrowthStep());
            ASSERT_EQ(capacity + growthStep, memory->ReservedCapacity());
            ASSERT_EQ(1u, memory->UsedCapacity());
            const auto* bytes = static_cast<const std::byte*>(memory->Pointer());
            EXPECT_EQ(std::byte{0x5a}, *bytes);
            EXPECT_TRUE(IsFilledWith(bytes + capacity, growthStep, std::byte{0}));
        }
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

    TEST(HeapResizableDirectMemory, GrowthStepRoundsGrowthFromTheCurrentReservation)
    {
        HeapResizableDirectMemory memory;
        const auto initial = memory.ReservedCapacity();
        memory.GrowthStep(4);
        EXPECT_EQ(initial, memory.ReservedCapacity());
        memory.UsedCapacity(3);
        memory.ReservedCapacity(9);
        ASSERT_EQ(9u, memory.ReservedCapacity());
        static_cast<std::byte*>(memory.Pointer())[2] = std::byte{42};

        memory.Reserve(15);
        EXPECT_EQ(21u, memory.ReservedCapacity());
        memory.ReservedCapacity(25);
        EXPECT_EQ(25u, memory.ReservedCapacity());
        memory.ReservedCapacity(26);
        ASSERT_EQ(29u, memory.ReservedCapacity());
        EXPECT_EQ(3u, memory.UsedCapacity());
        const auto* bytes = static_cast<std::byte*>(memory.Pointer());
        EXPECT_EQ(std::byte{42}, bytes[2]);
        EXPECT_TRUE(IsFilledWith(bytes + 9, 20, std::byte{0}));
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

    TEST(HeapResizableDirectMemory, CopyConstructorCopiesUsedBytesIntoIndependentBlock)
    {
        HeapResizableDirectMemory source{8192};
        source.GrowthStep(7);
        source.UsedCapacity(5);
        auto* sourceBytes = static_cast<std::byte*>(source.Pointer());
        for (std::size_t i = 0; i < 5; ++i)
        {
            sourceBytes[i] = static_cast<std::byte>(0x10 + i);
        }

        HeapResizableDirectMemory copy{source};

        ASSERT_NE(nullptr, copy.Pointer());
        ASSERT_NE(source.Pointer(), copy.Pointer());
        EXPECT_EQ(source.ReservedCapacity(), copy.ReservedCapacity());
        EXPECT_EQ(7u, copy.GrowthStep());
        EXPECT_EQ(5u, copy.UsedCapacity());
        auto* copyBytes = static_cast<std::byte*>(copy.Pointer());
        EXPECT_TRUE(std::equal(sourceBytes, sourceBytes + 5, copyBytes));
        EXPECT_TRUE(IsFilledWith(copyBytes + 5, copy.ReservedCapacity() - 5, std::byte{0}));

        copyBytes[0] = std::byte{0x7f};
        EXPECT_EQ(std::byte{0x10}, sourceBytes[0]);
        copy.ReservedCapacity(copy.ReservedCapacity() * 2);
        EXPECT_EQ(std::byte{0x7f}, *static_cast<std::byte*>(copy.Pointer()));
        EXPECT_EQ(sourceBytes, source.Pointer());
    }

    TEST(HeapResizableDirectMemory, CopyOfEmptyReservationIsEmpty)
    {
        HeapResizableDirectMemory source;
        source.ReservedCapacity(0);

        HeapResizableDirectMemory copy{source};

        EXPECT_EQ(nullptr, copy.Pointer());
        EXPECT_EQ(0u, copy.ReservedCapacity());
        EXPECT_EQ(0u, copy.UsedCapacity());
    }

    TEST(HeapResizableDirectMemory, CopyAssignmentReplacesContentsWithoutSharingBlock)
    {
        HeapResizableDirectMemory source{4096};
        source.GrowthStep(7);
        source.UsedCapacity(1);
        *static_cast<std::byte*>(source.Pointer()) = std::byte{0x2a};
        HeapResizableDirectMemory target{16384};
        target.UsedCapacity(3);

        target = source;

        ASSERT_NE(source.Pointer(), target.Pointer());
        EXPECT_EQ(source.ReservedCapacity(), target.ReservedCapacity());
        EXPECT_EQ(7u, target.GrowthStep());
        EXPECT_EQ(1u, target.UsedCapacity());
        EXPECT_EQ(std::byte{0x2a}, *static_cast<std::byte*>(target.Pointer()));

        auto& self = target;
        target = self;
        EXPECT_EQ(std::byte{0x2a}, *static_cast<std::byte*>(target.Pointer()));
    }

    TEST(HeapResizableDirectMemory, MoveTransfersOwnershipAndLeavesSourceEmpty)
    {
        HeapResizableDirectMemory source{4096};
        source.GrowthStep(7);
        source.UsedCapacity(2);
        auto* block = source.Pointer();
        const auto reserved = source.ReservedCapacity();
        static_cast<std::byte*>(block)[1] = std::byte{0x33};

        HeapResizableDirectMemory moved{std::move(source)};

        EXPECT_EQ(block, moved.Pointer());
        EXPECT_EQ(7u, moved.GrowthStep());
        EXPECT_EQ(2u, moved.UsedCapacity());
        EXPECT_EQ(std::byte{0x33}, static_cast<std::byte*>(moved.Pointer())[1]);
        EXPECT_EQ(nullptr, source.Pointer());
        EXPECT_EQ(0u, source.ReservedCapacity());
        EXPECT_EQ(0u, source.UsedCapacity());
        EXPECT_EQ(1u, source.GrowthStep());

        source.ReservedCapacity(4096);
        ASSERT_NE(nullptr, source.Pointer());

        HeapResizableDirectMemory target{8192};
        target = std::move(moved);
        EXPECT_EQ(block, target.Pointer());
        EXPECT_EQ(7u, target.GrowthStep());
        EXPECT_EQ(reserved, target.ReservedCapacity());
        EXPECT_EQ(2u, target.UsedCapacity());
    }

    TEST(HeapResizableDirectMemory, SelfAssignmentKeepsBlockAndContents)
    {
        HeapResizableDirectMemory memory{4096};
        memory.UsedCapacity(2);
        auto* block = memory.Pointer();
        const auto reserved = memory.ReservedCapacity();
        static_cast<std::byte*>(block)[1] = std::byte{0x44};

        auto& self = memory;
        memory = std::move(self);

        EXPECT_EQ(block, memory.Pointer());
        EXPECT_EQ(reserved, memory.ReservedCapacity());
        EXPECT_EQ(2u, memory.UsedCapacity());
        EXPECT_EQ(std::byte{0x44}, static_cast<std::byte*>(memory.Pointer())[1]);

        memory = self;

        EXPECT_EQ(reserved, memory.ReservedCapacity());
        EXPECT_EQ(2u, memory.UsedCapacity());
        EXPECT_EQ(std::byte{0x44}, static_cast<std::byte*>(memory.Pointer())[1]);
    }

    TEST(HeapResizableDirectMemory, DescribesItselfWithObjectName)
    {
        const HeapResizableDirectMemory memory;
        EXPECT_EQ(std::format("Heap stored memory block at {} address.", static_cast<const void*>(memory.Pointer())),
                  memory.ObjectName());
    }

    static_assert(std::is_nothrow_move_constructible_v<HeapResizableDirectMemory>);
    static_assert(std::is_nothrow_move_assignable_v<HeapResizableDirectMemory>);
}
