#include <array>
#include <type_traits>
#include <utility>

#include <Platform.Memory.h>
#include <gtest/gtest.h>

namespace Platform::Memory::Tests
{
    static_assert(CFixedDirectMemory<HeapFixedDirectMemory>);
    static_assert(CFixedDirectMemory<FileMappedFixedDirectMemory>);
    static_assert(!CResizableDirectMemory<HeapFixedDirectMemory>);
    static_assert(!CResizableDirectMemory<FileMappedFixedDirectMemory>);

    static_assert(CFixedDirectMemory<IFixedDirectMemory>);
    static_assert(!std::is_polymorphic_v<HeapFixedDirectMemory>);
    static_assert(!std::is_polymorphic_v<FileMappedFixedDirectMemory>);

    void CheckFixedView(CFixedDirectMemory auto& memory)
    {
        const auto capacity = memory.Size();
        auto* address = memory.Pointer();
        auto values = AsRawMemory<int>(memory);
        ASSERT_EQ(capacity / sizeof(int), values.Length());
        EXPECT_EQ(0, values.AsSpan().back());
        values.AsSpan().back() = 42;
        EXPECT_THROW(values.GrowFilled(1, 7), OverGrowException);
        EXPECT_EQ(42, values.AsSpan().back());
        values.Shrink(1);
        values.ShrinkToFit();
        values.GrowZeroed(1);
        EXPECT_EQ(0, values.AsSpan().back());
        values.Clear();
        values.GrowFilled(2, 5);
        EXPECT_THROW(values.Reserve(capacity), OverGrowException);
        EXPECT_EQ(2u, values.Length());
        EXPECT_EQ(5, values.Slice(1, 1)[0]);
        EXPECT_EQ(address, memory.Pointer());
        EXPECT_EQ(capacity, memory.Capacity());
    }

    TEST(FixedDirectMemory, HeapHasStableZeroedStorage)
    {
        HeapFixedDirectMemory memory(1);
        EXPECT_EQ(memory.MinimumCapacity, memory.Capacity());
        CheckFixedView(memory);
    }

    TEST(FixedDirectMemory, BothBackendsShareTheFixedInterface)
    {
        TemporaryFileMappedResizableDirectMemory temporary;
        temporary.Close();
        BasicHeapFixedDirectMemory<IFixedDirectMemory> heap(1);
        BasicFileMappedFixedDirectMemory<IFixedDirectMemory> file(temporary.Path.string(), 1);
        for (IFixedDirectMemory* view : std::array<IFixedDirectMemory*, 2>{&heap, &file})
        {
            CheckFixedView(*view);
            EXPECT_EQ(view->Pointer(), std::as_const(*view).Pointer());
        }
    }

    TEST(FixedDirectMemory, ReopenPreservesTheEntireMapping)
    {
        TemporaryFileMappedResizableDirectMemory temporary;
        const auto path = temporary.Path.string();
        temporary.Close();
        const auto size = 2 * FileMappedFixedDirectMemory::MinimumCapacity;
        {
            FileMappedFixedDirectMemory memory(path, size);
            CheckFixedView(memory);
            AsRawMemory<int>(memory).AsSpan().back() = 42;
            memory.Flush();
        }
        FileMappedFixedDirectMemory reopened(path);
        EXPECT_EQ(size, reopened.Size());
        EXPECT_EQ(42, AsRawMemory<int>(reopened).AsSpan().back());
    }
}
