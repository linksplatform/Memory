#include <cstddef>
#include <cstdint>
#include <stdexcept>
#include <string>
#include <vector>

// Optional static polymorphism (issue #75): the C* concepts describe the same members as the
// I* interfaces, so generic code can accept any matching type without virtual dispatch, and a
// type does not have to derive from an interface to be used.
namespace Platform::Memory::Tests
{
    // A memory that derives from no interface.
    class PlainArrayMemory
    {
        std::vector<std::uint32_t> _items;

    public:
        explicit PlainArrayMemory(std::size_t length) : _items(length) {}
        std::size_t Size() const { return _items.size() * sizeof(std::uint32_t); }
        std::size_t Length() const { return _items.size(); }
        std::uint32_t Get(std::size_t index) const { return _items.at(index); }
        void Set(std::size_t index, std::uint32_t value) { _items.at(index) = value; }
        std::uint32_t& operator[](std::size_t index) { return _items[index]; }
        const std::uint32_t& operator[](std::size_t index) const { return _items[index]; }
    };

    static_assert(CMemory<IMemory>);
    static_assert(CDirectMemory<IDirectMemory>);
    static_assert(CResizableDirectMemory<IResizableDirectMemory>);
    static_assert(CArrayMemory<IArrayMemory<std::int64_t>, std::int64_t>);

    static_assert(CResizableDirectMemory<HeapResizableDirectMemory>);
    static_assert(CResizableDirectMemory<FileMappedResizableDirectMemory>);
    static_assert(CResizableDirectMemory<TemporaryFileMappedResizableDirectMemory>);
    static_assert(CDirectMemory<DirectMemoryAsArrayMemoryAdapter<std::int64_t>>);
    static_assert(!CResizableDirectMemory<DirectMemoryAsArrayMemoryAdapter<std::int64_t>>);

    static_assert(CArrayMemory<ArrayMemory<std::string>, std::string>);
    static_assert(CArrayMemory<FileArrayMemory<std::int64_t>, std::int64_t>);
    static_assert(CArrayMemory<DirectMemoryAsArrayMemoryAdapter<std::int64_t>, std::int64_t>);
    static_assert(CArrayMemory<PlainArrayMemory, std::uint32_t>);
    static_assert(!CDirectMemory<PlainArrayMemory>);
    static_assert(!CArrayMemory<ArrayMemory<std::string>, std::int64_t>);
    static_assert(!CMemory<int>);
    static_assert(!CMemory<std::vector<int>>);

    template <CResizableDirectMemory TMemory>
    void AppendByte(TMemory& memory, std::byte value)
    {
        const auto used = memory.UsedCapacity();
        if (used == memory.ReservedCapacity())
        {
            memory.ReservedCapacity(used * 2 + 1);
        }
        memory.UsedCapacity(used + 1);
        static_cast<std::byte*>(memory.Pointer())[used] = value;
    }

    template <typename TElement, CArrayMemory<TElement> TMemory>
    TElement Sum(const TMemory& memory)
    {
        TElement sum{};
        for (std::size_t index = 0; index < memory.Length(); ++index)
        {
            sum += memory[index];
        }
        return sum;
    }

    TEST(MemoryConcepts, GenericCodeWorksWithConcreteTypes)
    {
        HeapResizableDirectMemory heap;
        TemporaryFileMappedResizableDirectMemory file;
        for (int value = 1; value <= 3; ++value)
        {
            AppendByte(heap, static_cast<std::byte>(value));
            AppendByte(file, static_cast<std::byte>(value));
        }
        EXPECT_EQ(3u, heap.UsedCapacity());
        EXPECT_EQ(3u, file.UsedCapacity());
        EXPECT_EQ(std::byte{3}, static_cast<const std::byte*>(heap.Pointer())[2]);
        EXPECT_EQ(std::byte{3}, static_cast<const std::byte*>(file.Pointer())[2]);

        // The same template also accepts the interface, so dynamic dispatch stays available.
        IResizableDirectMemory& dynamic = heap;
        AppendByte(dynamic, std::byte{4});
        EXPECT_EQ(4u, heap.UsedCapacity());
    }

    TEST(MemoryConcepts, AcceptTypesThatDoNotDeriveFromInterfaces)
    {
        PlainArrayMemory plain(3);
        plain[0] = 1;
        plain.Set(2, 5);
        EXPECT_EQ(6u, Sum<std::uint32_t>(plain));

        ArrayMemory<std::int64_t> array(2);
        array[1] = 7;
        EXPECT_EQ(7, Sum<std::int64_t>(array));
        const IArrayMemory<std::int64_t>& dynamic = array;
        EXPECT_EQ(7, Sum<std::int64_t>(dynamic));
    }
}
