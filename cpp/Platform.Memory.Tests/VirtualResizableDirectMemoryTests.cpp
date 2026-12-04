#include <gtest/gtest.h>
#include <cstddef>
#include <cstdint>
#include <limits>
#include <stdexcept>
#include <system_error>
#include <type_traits>
#include <utility>
#include <vector>

#include "CArrayMemory.h"
#include "CResizableDirectMemory.h"
#include "ResizableDirectMemoryNotifications.h"
#include "VirtualArrayMemory.h"
#include "VirtualResizableDirectMemory.h"

namespace Platform::Memory::Tests
{
    static_assert(CResizableDirectMemory<VirtualResizableDirectMemory>);
    static_assert(CArrayMemory<VirtualArrayMemory<std::uint32_t>, std::uint32_t>);

    TEST(VirtualResizableDirectMemoryTests, MapsLazilyAndRoundsAccessibleCapacityToPages)
    {
        VirtualResizableDirectMemory memory;
        const auto page = memory.MinimumCapacity;
        EXPECT_EQ(nullptr, memory.Pointer());
        EXPECT_EQ(0u, memory.ReservedCapacity());

        memory.Reserve(page + 1);
        ASSERT_NE(nullptr, memory.Pointer());
        EXPECT_EQ(0u, memory.Size());
        EXPECT_EQ(2 * page, memory.ReservedCapacity());
        EXPECT_EQ(0u, reinterpret_cast<std::uintptr_t>(memory.Pointer()) % page);
        EXPECT_EQ(std::byte{}, static_cast<const std::byte*>(memory.Pointer())[2 * page - 1]);
    }

    TEST(VirtualResizableDirectMemoryTests, CommitsAndReleasesPagesInPlace)
    {
        using Memory = BasicVirtualResizableDirectMemory<IResizableDirectMemory>;
        const auto page = Memory::MinimumCapacity;
        Memory backing(1, 8 * page);
        IResizableDirectMemory& memory = backing;
        auto* address = static_cast<std::byte*>(memory.Pointer());
        std::vector<std::size_t> changes;
        backing.SetCapacityChangedCallback([&](std::size_t, std::size_t capacity) { changes.push_back(capacity); });
        backing.SetPointerChangedCallback([](void*, void*) { ADD_FAILURE() << "The virtual range moved."; });

        memory.Resize(1);
        address[0] = std::byte{77};
        memory.Resize(2 * page + 1);
        ASSERT_EQ(address, memory.Pointer());
        EXPECT_EQ(3 * page, memory.ReservedCapacity());
        EXPECT_EQ(std::byte{77}, address[0]);
        EXPECT_EQ(std::byte{}, address[2 * page]);
        address[2 * page] = std::byte{99};

        memory.Resize(1);
        EXPECT_EQ(3 * page, memory.ReservedCapacity());
        memory.ShrinkToFit();
        memory.ShrinkToFit();
        EXPECT_EQ(page, memory.ReservedCapacity());
        ASSERT_EQ(address, memory.Pointer());
        memory.Resize(2 * page + 1);
        ASSERT_EQ(address, memory.Pointer());
        EXPECT_EQ(std::byte{77}, address[0]);
        EXPECT_EQ(std::byte{}, address[2 * page]);
        EXPECT_EQ((std::vector{3 * page, page, 3 * page}), changes);
    }

    TEST(VirtualResizableDirectMemoryTests, DoublesOnGrowthAndUnmapsAtZero)
    {
        const auto page = VirtualResizableDirectMemory::MinimumCapacity;
        VirtualResizableDirectMemory memory(3 * page);
        const auto* address = memory.Pointer();
        memory.Resize(3 * page + 1);
        EXPECT_EQ(6 * page, memory.ReservedCapacity());
        EXPECT_EQ(address, memory.Pointer());
        memory.Resize(0);
        memory.ShrinkToFit();
        EXPECT_EQ(nullptr, memory.Pointer());
        EXPECT_EQ(0u, memory.ReservedCapacity());
        memory.Resize(1);
        EXPECT_EQ(std::byte{}, *static_cast<const std::byte*>(memory.Pointer()));
    }

    TEST(VirtualResizableDirectMemoryTests, RejectsOversizeGrowthAndPreservesDataAcrossCopyAndMove)
    {
        const auto page = VirtualResizableDirectMemory::MinimumCapacity;
        VirtualResizableDirectMemory memory(1, 3 * page);
        memory.Resize(1);
        auto* address = static_cast<std::byte*>(memory.Pointer());
        *address = std::byte{42};

        EXPECT_THROW(memory.Resize(3 * page + 1), std::length_error);
        EXPECT_THROW(memory.Resize((std::numeric_limits<std::size_t>::max)()), std::length_error);
        ASSERT_EQ(address, memory.Pointer());
        EXPECT_EQ(page, memory.ReservedCapacity());
        EXPECT_EQ(1u, memory.Size());
        EXPECT_EQ(std::byte{42}, *address);

        VirtualResizableDirectMemory copy(memory);
        EXPECT_NE(address, copy.Pointer());
        EXPECT_EQ(std::byte{42}, *static_cast<const std::byte*>(copy.Pointer()));
        VirtualResizableDirectMemory moved(std::move(memory));
        EXPECT_EQ(nullptr, memory.Pointer());
        moved.Resize(3 * page);
        ASSERT_EQ(address, moved.Pointer());
        EXPECT_EQ(std::byte{42}, *address);
    }

    TEST(VirtualResizableDirectMemoryTests, AutomaticAddressRangeReportsRelocation)
    {
        BasicVirtualResizableDirectMemory<ResizableDirectMemoryNotifications> memory(1);
        memory.Resize(1);
        auto* address = static_cast<std::byte*>(memory.Pointer());
        *address = std::byte{42};
        constexpr std::size_t size = 64 * 1024 * 1024 + 1;
        int changes = 0;
        memory.SetPointerChangedCallback([&](void* before, void* after)
        {
            EXPECT_EQ(address, before);
            EXPECT_EQ(memory.Pointer(), after);
            EXPECT_EQ(size, memory.Size());
            ++changes;
        });

        memory.Resize(size);

        EXPECT_NE(address, memory.Pointer());
        EXPECT_EQ(1, changes);
        const auto* bytes = static_cast<const std::byte*>(memory.Pointer());
        EXPECT_EQ(std::byte{42}, bytes[0]);
        EXPECT_EQ(std::byte{}, bytes[size - 1]);
    }

    class FailingVirtualReservation : public NativeVirtualMemoryReservation
    {
        public: using NativeVirtualMemoryReservation::NativeVirtualMemoryReservation;
        public: inline static bool FailCommit = false;

        public: void Commit(std::size_t offset, std::size_t length)
        {
            if (FailCommit)
            {
                throw std::system_error(std::make_error_code(std::errc::not_enough_memory));
            }
            NativeVirtualMemoryReservation::Commit(offset, length);
        }
    };

    TEST(VirtualResizableDirectMemoryTests, MapperFailurePreservesTheReservationAndAllowsRetry)
    {
        const auto page = VirtualResizableDirectMemory::MinimumCapacity;
        MappedVirtualResizableDirectMemory<FailingVirtualReservation> memory(1, 4 * page);
        memory.Resize(1);
        auto* address = static_cast<std::byte*>(memory.Pointer());
        *address = std::byte{123};
        FailingVirtualReservation::FailCommit = true;
        EXPECT_THROW(memory.Resize(page + 1), std::system_error);
        FailingVirtualReservation::FailCommit = false;
        ASSERT_EQ(address, memory.Pointer());
        EXPECT_EQ(page, memory.ReservedCapacity());
        EXPECT_EQ(1u, memory.Size());
        EXPECT_EQ(std::byte{123}, *address);
        memory.Resize(page + 1);
        EXPECT_EQ(address, memory.Pointer());
    }

    TEST(VirtualArrayMemoryTests, KeepsAFixedLengthAndChecksElementBounds)
    {
        const auto count = VirtualResizableDirectMemory::MinimumCapacity / sizeof(std::uint32_t) + 1;
        VirtualArrayMemory<std::uint32_t, IArrayMemory<std::uint32_t>> backing(count);
        IArrayMemory<std::uint32_t>& array = backing;
        EXPECT_EQ(count, array.Length());
        EXPECT_EQ(count * sizeof(std::uint32_t), array.Size());
        EXPECT_EQ(0u, array.Get(0));
        backing[count - 1] = 456;
        backing[0] = backing[count - 1];
        EXPECT_EQ(456u, array.Get(count - 1));
        EXPECT_EQ(456u, array.Get(0));
        EXPECT_THROW(array.Get(count), std::out_of_range);
        EXPECT_THROW(array.Set(count, 7), std::out_of_range);
        const auto oversizedLength = (std::numeric_limits<std::size_t>::max)();
        EXPECT_THROW(VirtualArrayMemory<std::uint32_t>{oversizedLength}, std::length_error);
        VirtualArrayMemory<std::uint32_t> empty;
        EXPECT_EQ(0u, empty.Length());
    }

    TEST(VirtualArrayMemoryTests, GrowsWithinItsFixedElementCapacity)
    {
        VirtualArrayMemory<std::uint32_t> array(3, 0);
        EXPECT_EQ(0u, array.Length());
        EXPECT_EQ(3u, array.Capacity());
        array.Resize(3, 7);
        EXPECT_EQ(7u, array.Get(0));
        EXPECT_EQ(7u, array.Get(2));
        array.Resize(1);
        EXPECT_THROW(array.Get(1), std::out_of_range);
        array.Resize(2);
        EXPECT_EQ(7u, array.Get(0));
        EXPECT_EQ(0u, array.Get(1));
        EXPECT_THROW(array.Resize(4), std::out_of_range);
        EXPECT_EQ(2u, array.Length());

        auto moved = std::move(array);
        EXPECT_EQ(0u, array.Capacity());
        EXPECT_EQ(3u, moved.Capacity());
        EXPECT_EQ(7u, moved.Get(0));
    }
}
