#include <array>
#include <cstddef>
#include <cstdint>
#include <format>
#include <limits>
#include <stdexcept>
#include <string>
#include <type_traits>

// Mirrors csharp/Platform.Memory.Tests/ArrayMemoryTests.cs: Size() reports bytes, Length() reports
// complete elements, and checked reads (Get) reject indices at or past Length().
namespace Platform::Memory::Tests
{
    using Int64 = std::int64_t;

    // Memories with IArrayMemory<Int64> in their optional TBase list, for the interface tests.
    using DynamicArrayMemory = ArrayMemory<Int64, IArrayMemory<Int64>>;
    using DynamicAdapter = DirectMemoryAsArrayMemoryAdapter<Int64, HeapResizableDirectMemory, IArrayMemory<Int64>>;

    // Generic over CArrayMemory, so the same checks run with and without virtual dispatch.
    template <CArrayMemory<Int64> TMemory>
    void AssertArrayContract(TMemory& memory)
    {
        ASSERT_EQ(24u, memory.Size());
        ASSERT_EQ(3u, memory.Length());
        for (std::size_t index = 0; index < memory.Length(); ++index)
        {
            memory.Set(index, static_cast<Int64>(index) + 10);
            EXPECT_EQ(static_cast<Int64>(index) + 10, memory.Get(index));
        }

        EXPECT_THROW(static_cast<void>(memory.Get(memory.Length())), std::out_of_range);
        EXPECT_THROW(static_cast<void>(memory.Get((std::numeric_limits<std::size_t>::max)())), std::out_of_range);
    }

    // const-correct reads and operator[] through the interface (issue #89).
    void AssertInterfaceSubscript(IArrayMemory<Int64>& memory)
    {
        ASSERT_EQ(3u, memory.Length());
        memory[0] = 5;
        memory[1] = memory[0];
        Int64 value = memory[1];
        EXPECT_EQ(5, value);
        EXPECT_THROW(memory[3] = 1, std::out_of_range);
        EXPECT_THROW(static_cast<void>(static_cast<Int64>(memory[3])), std::out_of_range);

        const IArrayMemory<Int64>& constMemory = memory;
        EXPECT_EQ(24u, constMemory.Size());
        EXPECT_EQ(24u, constMemory.size());
        EXPECT_EQ(3u, constMemory.Length());
        EXPECT_EQ(3u, constMemory.length());
        EXPECT_EQ(5, constMemory.Get(1));
        EXPECT_EQ(5, constMemory[0]);
        EXPECT_THROW(static_cast<void>(constMemory[3]), std::out_of_range);
    }

    template <CArrayMemory<Int64> TMemory>
    void AssertEmpty(TMemory& memory)
    {
        EXPECT_EQ(0u, memory.Size());
        EXPECT_EQ(0u, memory.Length());
        EXPECT_THROW(static_cast<void>(memory.Get(0)), std::out_of_range);
    }

    TEST(ArrayMemory, ReportsSizeInBytes)
    {
        ArrayMemory<Int64> memory(3);
        EXPECT_EQ(24u, memory.Size());
        EXPECT_EQ(24u, memory.size());
        EXPECT_EQ(3u, memory.length());

        DynamicArrayMemory dynamic(3);
        IMemory& asMemory = dynamic;
        EXPECT_EQ(24u, asMemory.Size());
        EXPECT_EQ(24u, asMemory.size());

        ArrayMemory<std::string> strings(3);
        EXPECT_EQ(3 * sizeof(std::string), strings.Size());
        EXPECT_EQ(3u, strings.Length());
    }

    TEST(ArrayMemory, UsesElementLengthAndChecksReads)
    {
        ArrayMemory<Int64> memory(3);
        AssertArrayContract(memory);
        ArrayMemory<Int64> empty;
        AssertEmpty(empty);
        ArrayMemory<Int64> zeroLength(0);
        AssertEmpty(zeroLength);

        DynamicArrayMemory dynamic(3);
        IArrayMemory<Int64>& asInterface = dynamic;
        AssertArrayContract(asInterface);
        DynamicArrayMemory dynamicEmpty;
        IArrayMemory<Int64>& emptyInterface = dynamicEmpty;
        AssertEmpty(emptyInterface);
    }

    TEST(ArrayMemory, SupportsSubscriptAndConstReadsThroughInterface)
    {
        DynamicArrayMemory memory(3);
        AssertInterfaceSubscript(memory);
        EXPECT_EQ(5, memory[1]);
    }

    TEST(ArrayMemory, CheckedWritesRejectIndicesPastLength)
    {
        ArrayMemory<Int64> memory(2);
        EXPECT_THROW(memory.Set(2, 1), std::out_of_range);
        EXPECT_EQ(0, memory.Get(0));
        EXPECT_EQ(0, memory.Get(1));
    }

    TEST(ArrayMemory, SubscriptReturnsReferencesToElements)
    {
        // Scenario from the simple_test.cpp of PR #82.
        ArrayMemory<int> memory(10);
        memory[0] = 42;
        memory[1] = 100;
        EXPECT_EQ(42, memory[0]);
        EXPECT_EQ(100, memory.Get(1));
        EXPECT_EQ(10 * sizeof(int), memory.Size());
        EXPECT_EQ(10u, memory.Length());

        const auto& constMemory = memory;
        EXPECT_EQ(42, constMemory[0]);
    }

    TEST(ArrayMemory, StoresNonTrivialElements)
    {
        ArrayMemory<std::string> memory(2);
        memory.Set(1, "value");
        EXPECT_EQ("value", memory.Get(1));
        EXPECT_EQ("", memory[0]);
    }

    TEST(DirectMemoryAsArrayMemoryAdapter, UsesCurrentElementLengthAndChecksReads)
    {
        HeapResizableDirectMemory heapMemory;
        DirectMemoryAsArrayMemoryAdapter<Int64, HeapResizableDirectMemory> memory(heapMemory);
        AssertEmpty(memory);

        heapMemory.Resize(24);
        AssertArrayContract(memory);

        heapMemory.Resize(17);
        EXPECT_EQ(17u, memory.Size());
        EXPECT_EQ(2u, memory.Length());
        EXPECT_EQ(11, memory.Get(1));
        EXPECT_THROW(static_cast<void>(memory.Get(2)), std::out_of_range);
        EXPECT_THROW(memory.Set(2, 0), std::out_of_range);
    }

    TEST(DirectMemoryAsArrayMemoryAdapter, SupportsSubscriptAndConstReadsThroughInterface)
    {
        HeapResizableDirectMemory heapMemory;
        heapMemory.Resize(24);
        DynamicAdapter memory(heapMemory);
        AssertInterfaceSubscript(memory);
        EXPECT_EQ(5, memory[1]);
        const auto& constMemory = memory;
        EXPECT_EQ(heapMemory.Pointer(), constMemory.Pointer());
    }

    TEST(DirectMemoryAsArrayMemoryAdapter, DescribesItselfWithObjectName)
    {
        HeapResizableDirectMemory heapMemory;
        const DirectMemoryAsArrayMemoryAdapter<std::byte, HeapResizableDirectMemory> memory(heapMemory);
        EXPECT_EQ(std::format("Array as memory block at '{}' address.", static_cast<const void*>(heapMemory.Pointer())),
                  memory.ObjectName());
    }

    // TElement must be trivially copyable, like `where TElement : struct` in C# (issue #132).
    template <typename TElement>
    concept AdapterElement = requires { sizeof(DirectMemoryAsArrayMemoryAdapter<TElement, HeapResizableDirectMemory>); };
    static_assert(AdapterElement<Int64>);
    static_assert(AdapterElement<std::array<std::byte, 3>>);
    static_assert(!AdapterElement<std::string>);

    template <typename TElement>
    concept FileArrayElement = requires { sizeof(FileArrayMemory<TElement>); };
    static_assert(FileArrayElement<Int64>);
    static_assert(!FileArrayElement<std::string>);

    TEST(DirectMemoryAsArrayMemoryAdapter, RejectsMemoryNotAlignedToElementSize)
    {
        HeapResizableDirectMemory heapMemory;
        heapMemory.Resize(17);
        using Adapter = DirectMemoryAsArrayMemoryAdapter<Int64, HeapResizableDirectMemory>;
        EXPECT_THROW(Adapter{heapMemory}, std::invalid_argument);
        heapMemory.Resize(16);
        EXPECT_NO_THROW(Adapter{heapMemory});
    }

    TEST(DirectMemoryAsArrayMemoryAdapter, SharesTheWrappedBlock)
    {
        // Scenario from the simple_test.cpp of PR #82.
        HeapResizableDirectMemory heapMemory;
        heapMemory.Resize(1024);
        DirectMemoryAsArrayMemoryAdapter<std::byte, HeapResizableDirectMemory> adapter(heapMemory);
        EXPECT_EQ(1024u, adapter.Size());
        EXPECT_EQ(1024u, adapter.Length());
        EXPECT_EQ(heapMemory.Pointer(), adapter.Pointer());

        adapter[0] = std::byte{0xFF};
        adapter.Set(1, std::byte{0xAB});
        EXPECT_EQ(std::byte{0xFF}, adapter.Get(0));
        EXPECT_EQ(std::byte{0xAB}, adapter[1]);
        EXPECT_EQ(std::byte{0xAB}, static_cast<const std::byte*>(heapMemory.Pointer())[1]);

        const auto& constAdapter = adapter;
        EXPECT_EQ(std::byte{0xFF}, constAdapter[0]);
    }

    TEST(DirectMemoryAsArrayMemoryAdapter, FollowsReallocationOfTheWrappedBlock)
    {
        HeapResizableDirectMemory heapMemory;
        heapMemory.Resize(sizeof(Int64));
        DirectMemoryAsArrayMemoryAdapter<Int64, HeapResizableDirectMemory> adapter(heapMemory);
        adapter.Set(0, 0x0102030405060708);

        heapMemory.Reserve(heapMemory.ReservedCapacity() * 4 - heapMemory.UsedCapacity());
        heapMemory.Resize(2 * sizeof(Int64));

        EXPECT_EQ(heapMemory.Pointer(), adapter.Pointer());
        EXPECT_EQ(2u, adapter.Length());
        EXPECT_EQ(0x0102030405060708, adapter.Get(0));
        EXPECT_EQ(0, adapter.Get(1));
    }

    // With TMemory = IDirectMemory the adapter wraps any memory that implements that interface,
    // and with both interfaces in TBase it can be used through either of them, like the C# class.
    TEST(DirectMemoryAsArrayMemoryAdapter, WrapsAnyDirectMemoryThroughTheInterface)
    {
        BasicHeapResizableDirectMemory<IResizableDirectMemory> heapMemory;
        heapMemory.Resize(24);
        IDirectMemory& directMemory = heapMemory;
        DirectMemoryAsArrayMemoryAdapter<Int64, IDirectMemory, IArrayMemory<Int64>, IDirectMemory> adapter(directMemory);

        IArrayMemory<Int64>& asArray = adapter;
        AssertArrayContract(asArray);
        IDirectMemory& asDirect = adapter;
        EXPECT_EQ(heapMemory.Pointer(), asDirect.Pointer());
        EXPECT_EQ(24u, asDirect.Size());
        EXPECT_EQ(12, static_cast<const Int64*>(asDirect.Pointer())[2]);
    }
}

namespace Platform::Memory::Tests
{
    TEST(ArrayMemoryAsDirectMemoryAdapter, SharesStorageThroughDirectInterface)
    {
        DynamicArrayMemory source(3);
        ArrayMemoryAsDirectMemoryAdapter<Int64, IDirectMemory> view(source);
        static_assert(CDirectMemory<decltype(view)>);
        IDirectMemory& direct = view;
        ASSERT_EQ(3 * sizeof(Int64), direct.Size());
        auto* values = static_cast<Int64*>(direct.Pointer());
        source.Set(2, 99);
        EXPECT_EQ(99, values[2]);
        values[0] = 77;
        EXPECT_EQ(77, source.Get(0));

        ArrayMemory<Int64> empty;
        ArrayMemoryAsDirectMemoryAdapter<Int64> zero(empty);
        EXPECT_EQ(nullptr, zero.Pointer());
        EXPECT_EQ(0u, zero.Size());
    }

    TEST(ArrayMemoryAsDirectMemoryAdapter, SnapshotSupportsInterfacesAndStaticDispatch)
    {
        DynamicArrayMemory source(2);
        source.Set(1, 23);
        ArrayMemoryAsDirectMemoryAdapterGeneral<Int64, IArrayMemory<Int64>, IDirectMemory> snapshot(source);
        const IDirectMemory& direct = snapshot;
        ASSERT_EQ(2 * sizeof(Int64), direct.Size());
        auto* values = static_cast<Int64*>(snapshot.Pointer());
        EXPECT_EQ(23, values[1]);
        values[1] = 45;
        EXPECT_EQ(values, direct.Pointer());
        EXPECT_EQ(23, source.Get(1));
        snapshot.SyncToArrayMemory();
        EXPECT_EQ(45, source.Get(1));

        ArrayMemoryAsDirectMemoryAdapterGeneral<Int64, DynamicArrayMemory> copy(source, true);
        static_assert(CDirectMemory<decltype(copy)>);
        EXPECT_TRUE(copy.IsReadOnly());
        source.Set(1, 66);
        copy.SyncToArrayMemory();
        EXPECT_EQ(66, source.Get(1));
        source = DynamicArrayMemory(1);
        EXPECT_THROW(snapshot.SyncToArrayMemory(), std::logic_error);
    }
}

namespace Platform::Memory::Tests
{
    TEST(FunctionArrayMemory, ReadsAreLazyAndNeverCached)
    {
        using View = FunctionArrayMemory<std::size_t>;
        static_assert(CArrayMemory<View, std::size_t>);
        constexpr auto maximum = (std::numeric_limits<std::size_t>::max)();
        std::size_t calls = 0;
        View view(maximum / sizeof(std::size_t), [&](std::size_t i) { return i + ++calls; });
        EXPECT_FALSE(view.CanWrite());
        EXPECT_EQ(maximum - maximum % sizeof(std::size_t), view.Size());
        const auto last = view.Length() - 1;
        EXPECT_EQ(last + 1, std::as_const(view)[last]);
        EXPECT_EQ(last + 2, view.Get(last));
        EXPECT_THROW(view[0] = 1, std::logic_error);
        EXPECT_THROW(View(maximum, [](std::size_t i) { return i; }), std::length_error);
        EXPECT_THROW(View(1, {}), std::invalid_argument);
    }

    TEST(FunctionArrayMemory, WriterControlsRetentionAndBoundsAreCheckedFirst)
    {
        int writes = 0;
        FunctionArrayMemory<int, IArrayMemory<int>> view(3,
            [](std::size_t i) { return static_cast<int>(i); },
            [&](std::size_t i, int value)
            {
                EXPECT_EQ(2u, i);
                EXPECT_EQ(1, value);
                ++writes;
            });
        EXPECT_TRUE(view.CanWrite());
        view[2] = view[1];
        IArrayMemory<int>& memory = view;
        memory[2] = memory[1];
        EXPECT_EQ(2, memory.Get(2));
        EXPECT_THROW(memory[3] = 0, std::out_of_range);
        EXPECT_THROW(static_cast<void>(memory.Get(3)), std::out_of_range);
        EXPECT_EQ(2, writes);
        FunctionArrayMemory<int> empty(0, [](std::size_t) { return 0; });
        EXPECT_THROW(static_cast<void>(empty.Get(0)), std::out_of_range);
        EXPECT_THROW(empty[0] = 0, std::out_of_range);
    }
}
