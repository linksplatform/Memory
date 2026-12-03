#include <algorithm>
#include <array>
#include <cstddef>
#include <new>
#include <utility>

#ifdef PLATFORM_MEMORY_TEST_WRAP_REALLOC
namespace
{
    bool failNextReallocation = false;
}

extern "C" void* __real_realloc(void* pointer, std::size_t capacity);

extern "C" void* __wrap_realloc(void* pointer, std::size_t capacity)
{
    if (std::exchange(failNextReallocation, false))
    {
        return nullptr;
    }
    return __real_realloc(pointer, capacity);
}
#endif

namespace Platform::Memory::Tests
{
    TEST(HeapResizableDirectMemory, CopiesUsedBytesIntoAnIndependentAllocation)
    {
        HeapResizableDirectMemory source{4096};
        const std::array bytes{std::byte{1}, std::byte{42}, std::byte{255}};
        source.UsedCapacity(bytes.size());
        auto sourceBytes = static_cast<std::byte*>(source.Pointer());
        std::copy(bytes.begin(), bytes.end(), sourceBytes);
        sourceBytes[bytes.size()] = std::byte{17};

        HeapResizableDirectMemory copy(source);

        ASSERT_NE(copy.Pointer(), nullptr);
        EXPECT_NE(copy.Pointer(), source.Pointer());
        EXPECT_EQ(copy.ReservedCapacity(), source.ReservedCapacity());
        ASSERT_EQ(copy.UsedCapacity(), bytes.size());
        auto copyBytes = static_cast<std::byte*>(copy.Pointer());
        EXPECT_TRUE(std::equal(bytes.begin(), bytes.end(), copyBytes));
        EXPECT_EQ(copyBytes[bytes.size()], std::byte{0});
        copyBytes[0] = std::byte{9};
        EXPECT_EQ(sourceBytes[0], bytes[0]);
    }

    TEST(HeapResizableDirectMemory, CopiesAnEmptyReservation)
    {
        HeapResizableDirectMemory source{4096};
        HeapResizableDirectMemory copy(source);

        ASSERT_NE(copy.Pointer(), nullptr);
        EXPECT_NE(copy.Pointer(), source.Pointer());
        EXPECT_EQ(copy.ReservedCapacity(), source.ReservedCapacity());
        EXPECT_EQ(copy.UsedCapacity(), 0u);
        EXPECT_EQ(static_cast<std::byte*>(copy.Pointer())[copy.ReservedCapacity() - 1], std::byte{0});

        source.ReservedCapacity(0);
        copy = source;
        EXPECT_EQ(copy.Pointer(), nullptr);
        EXPECT_EQ(copy.ReservedCapacity(), 0u);
        EXPECT_EQ(copy.UsedCapacity(), 0u);
    }

    TEST(HeapResizableDirectMemory, CopyAssignmentReplacesTheDestinationAllocation)
    {
        HeapResizableDirectMemory source{4096};
        source.UsedCapacity(1);
        *static_cast<std::byte*>(source.Pointer()) = std::byte{42};
        HeapResizableDirectMemory destination{source.ReservedCapacity() * 2};
        destination.UsedCapacity(2);

        destination = source;

        auto pointer = destination.Pointer();
        ASSERT_NE(pointer, nullptr);
        EXPECT_NE(pointer, source.Pointer());
        EXPECT_EQ(destination.ReservedCapacity(), source.ReservedCapacity());
        EXPECT_EQ(destination.UsedCapacity(), 1u);
        EXPECT_EQ(*static_cast<std::byte*>(pointer), std::byte{42});

        const auto& alias = destination;
        destination = alias;
        EXPECT_EQ(destination.Pointer(), pointer);
    }

    TEST(HeapResizableDirectMemory, TransfersAllocationAndLeavesMovedFromMemoryReusable)
    {
        HeapResizableDirectMemory source{4096};
        const auto reservedCapacity = source.ReservedCapacity();
        const auto pointer = source.Pointer();
        source.UsedCapacity(1);
        *static_cast<std::byte*>(pointer) = std::byte{42};

        HeapResizableDirectMemory moved(std::move(source));

        EXPECT_EQ(moved.Pointer(), pointer);
        EXPECT_EQ(moved.ReservedCapacity(), reservedCapacity);
        EXPECT_EQ(moved.UsedCapacity(), 1u);
        EXPECT_EQ(source.Pointer(), nullptr);
        EXPECT_EQ(source.ReservedCapacity(), 0u);
        EXPECT_EQ(source.UsedCapacity(), 0u);

        source.ReservedCapacity(reservedCapacity * 2);
        source.UsedCapacity(2);
        ASSERT_NE(source.Pointer(), nullptr);
        EXPECT_EQ(*static_cast<std::byte*>(source.Pointer()), std::byte{0});
        source = std::move(moved);

        ASSERT_EQ(source.Pointer(), pointer);
        EXPECT_EQ(source.ReservedCapacity(), reservedCapacity);
        EXPECT_EQ(source.UsedCapacity(), 1u);
        EXPECT_EQ(*static_cast<std::byte*>(source.Pointer()), std::byte{42});
        EXPECT_EQ(moved.Pointer(), nullptr);
        EXPECT_EQ(moved.ReservedCapacity(), 0u);
        EXPECT_EQ(moved.UsedCapacity(), 0u);

        auto& alias = source;
        source = std::move(alias);
        EXPECT_EQ(source.Pointer(), pointer);
    }

    TEST(HeapResizableDirectMemory, PreservesUsedBytesAndZeroesOnlyNewCapacity)
    {
        HeapResizableDirectMemory memory;
        const auto reservedCapacity = memory.ReservedCapacity();
        ASSERT_GT(reservedCapacity, 1u);
        memory.UsedCapacity(1);
        *static_cast<std::byte*>(memory.Pointer()) = std::byte{42};

        memory.ReservedCapacity(reservedCapacity * 2);

        auto bytes = static_cast<std::byte*>(memory.Pointer());
        EXPECT_EQ(bytes[0], std::byte{42});
        EXPECT_EQ(bytes[reservedCapacity], std::byte{0});
        EXPECT_EQ(bytes[memory.ReservedCapacity() - 1], std::byte{0});

        memory.ReservedCapacity(reservedCapacity);

        EXPECT_EQ(memory.ReservedCapacity(), reservedCapacity);
        EXPECT_EQ(memory.UsedCapacity(), 1u);
        EXPECT_EQ(*static_cast<std::byte*>(memory.Pointer()), std::byte{42});
    }

#ifdef PLATFORM_MEMORY_TEST_WRAP_REALLOC
    TEST(HeapResizableDirectMemory, FailedReallocationKeepsTheOriginalAllocation)
    {
        HeapResizableDirectMemory memory{4096};
        const auto reservedCapacity = memory.ReservedCapacity();
        const auto pointer = memory.Pointer();
        memory.UsedCapacity(1);
        *static_cast<std::byte*>(pointer) = std::byte{42};

        failNextReallocation = true;
        EXPECT_THROW(memory.ReservedCapacity(reservedCapacity * 2), std::bad_alloc);

        ASSERT_EQ(memory.Pointer(), pointer);
        EXPECT_EQ(memory.ReservedCapacity(), reservedCapacity);
        EXPECT_EQ(memory.UsedCapacity(), 1u);
        EXPECT_EQ(*static_cast<std::byte*>(memory.Pointer()), std::byte{42});

        memory.ReservedCapacity(reservedCapacity * 2);
        EXPECT_EQ(memory.ReservedCapacity(), reservedCapacity * 2);
        EXPECT_EQ(*static_cast<std::byte*>(memory.Pointer()), std::byte{42});
    }
#endif
}
