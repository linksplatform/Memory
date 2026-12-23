#pragma once

#include <cstdint>
#include <span>
#include <stdexcept>

#include "RawMemory.h"

namespace Platform::Memory
{
    template <typename T, typename TMemory> requires (CResizableDirectMemory<TMemory> || CFixedDirectMemory<TMemory>)
    auto AsRawMemory(TMemory& memory) { return RawMemory<T, TMemory>(memory); }

    // Read-only spans also work with writable direct storage.
    template <typename T, CDirectMemory TMemory> requires std::is_trivially_copyable_v<T>
    std::span<const T> AsReadOnlySpan(const TMemory& memory, std::size_t byteOffset, std::size_t length)
    {
        if (byteOffset > memory.Size() || length > (memory.Size() - byteOffset) / sizeof(T))
            throw std::out_of_range("The typed range exceeds the used bytes.");
        const auto* pointer = static_cast<const std::byte*>(memory.Pointer());
        if (!pointer && (byteOffset != 0 || length != 0))
            throw std::logic_error("The backing memory is closed or unallocated.");
        if (byteOffset != 0) pointer += byteOffset;
        if (pointer && reinterpret_cast<std::uintptr_t>(pointer) % alignof(T) != 0)
            throw std::invalid_argument("The view is not aligned for this element type.");
        return {reinterpret_cast<const T*>(pointer), length};
    }

    template <typename T, CDirectMemory TMemory> requires std::is_trivially_copyable_v<T>
    std::span<const T> AsReadOnlySpan(const TMemory& memory)
    {
        return AsReadOnlySpan<T>(memory, 0, memory.Size() / sizeof(T));
    }
}
