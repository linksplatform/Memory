#pragma once

#include <cstddef>
#include <functional>
#include <span>
#include <type_traits>

namespace Platform::Memory
{
    // Counts and slices are in elements. The caller owns the backing storage.
    template <typename T> requires std::is_trivially_copyable_v<T>
    class IRawMemory
    {
    public:
        virtual std::size_t Length() const = 0;
        virtual std::span<T> AsSpan() = 0;
        virtual std::span<T> Slice(std::size_t start, std::size_t length) = 0;
        virtual void GrowFilled(std::size_t count, T value) = 0;
        virtual void GrowZeroed(std::size_t count) = 0;
        virtual void GrowWith(std::size_t count, std::function<T(std::size_t)> factory) = 0;
        virtual void GrowFrom(std::span<const T> source) = 0;
        virtual void Shrink(std::size_t count) = 0;
        virtual void Truncate(std::size_t length) = 0;
        virtual void Clear() = 0;
        virtual void Resize(std::size_t length, T fill) = 0;
        virtual void Reserve(std::size_t additional) = 0;
        virtual void ShrinkToFit() = 0;
        virtual ~IRawMemory() = default;
    };
}
