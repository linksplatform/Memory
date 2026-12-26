#pragma once

#include <cstddef>

// Exercise exact reservations (including invalid shrinks) and the old size
// precondition. Resize and Reserve intentionally have different contracts.
#if defined(_MSC_VER)
#pragma warning(push)
#pragma warning(disable : 4996)
#elif defined(__GNUC__)
#pragma GCC diagnostic push
#pragma GCC diagnostic ignored "-Wdeprecated-declarations"
#endif
namespace Platform::Memory::Tests
{
    template <typename Memory>
    void SetLegacyReservation(Memory& memory, std::size_t capacity)
    {
        memory.ReservedCapacity(capacity);
    }

    template <typename Memory>
    void SetLegacySize(Memory& memory, std::size_t size)
    {
        memory.UsedCapacity(size);
    }
}
#if defined(_MSC_VER)
#pragma warning(pop)
#elif defined(__GNUC__)
#pragma GCC diagnostic pop
#endif
