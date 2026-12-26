#pragma once

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <functional>
#include <limits>
#include <span>
#include <stdexcept>
#include <type_traits>
#include <utility>

#include "CFixedDirectMemory.h"
#include "IRawMemory.h"
#include "IResizableDirectMemory.h"

namespace Platform::Memory
{
    namespace Internal
    {
        // A typed view can change its own length without changing the underlying allocation.
        template <typename TMemory>
        class FixedView
        {
            TMemory& _owner;
            std::size_t _used;

        public:
            explicit FixedView(TMemory& owner) : _owner(owner), _used(owner.Capacity()) {}
            void* Pointer() const { return _owner.Pointer(); }
            bool IsReadOnly() const
            {
                if constexpr (requires { _owner.IsReadOnly(); }) return _owner.IsReadOnly();
                return false;
            }
            std::size_t UsedCapacity() const { return _used; }
            std::size_t ReservedCapacity() const { return _owner.Capacity(); }
            void Reserve(std::size_t additional) const
            {
                const auto available = ReservedCapacity() - _used;
                if (additional > available) throw OverGrowException(additional, available);
            }
            void Resize(std::size_t size)
            {
                if (size > _used) Reserve(size - _used);
                _used = size;
            }
            void ShrinkToFit() const noexcept {}
        };
    }

    // Initialized typed growth over caller-owned storage. TBase optionally includes IRawMemory<T>.
    // A growth factory may inspect old elements, but must not mutate the backing storage.
    template <typename T, typename TMemory = IResizableDirectMemory, typename... TBase>
        requires std::is_trivially_copyable_v<T> && (CResizableDirectMemory<TMemory> || CFixedDirectMemory<TMemory>)
    class RawMemory : public TBase...
    {
        std::conditional_t<CResizableDirectMemory<TMemory>, TMemory&, Internal::FixedView<TMemory>> _memory;

        std::size_t Used() const
        {
            if constexpr (requires { _memory.IsReadOnly(); })
            {
                if (_memory.IsReadOnly()) throw std::logic_error("The memory is read-only.");
            }
            const auto used = _memory.UsedCapacity();
            if (used % sizeof(T) != 0) throw std::logic_error("Used capacity must contain whole elements.");
            if (used > _memory.ReservedCapacity()) throw std::logic_error("Used capacity exceeds reservation.");
            if (_memory.ReservedCapacity() != 0 && !_memory.Pointer())
                throw std::logic_error("The backing memory is closed or unallocated.");
            if (_memory.Pointer() && reinterpret_cast<std::uintptr_t>(_memory.Pointer()) % alignof(T) != 0)
                throw std::logic_error("The backing pointer is not aligned for this element type.");
            return used;
        }

        static std::size_t End(std::size_t start, std::size_t count)
        {
            constexpr auto maximum = static_cast<std::size_t>((std::numeric_limits<std::ptrdiff_t>::max)());
            if (start > maximum || count > (maximum - start) / sizeof(T))
                throw CapacityOverflowException("Typed capacity exceeds the addressable size.");
            return start + count * sizeof(T);
        }

        std::byte* Tail(std::size_t start, std::size_t end)
        {
            if (Used() != start || _memory.ReservedCapacity() < end)
                throw std::logic_error("The backing memory changed during growth.");
            return static_cast<std::byte*>(_memory.Pointer()) + start;
        }

        std::byte* ReserveTail(std::size_t start, std::size_t end)
        {
            _memory.Reserve(end - start);
            return Tail(start, end);
        }

    public:
        explicit RawMemory(TMemory& memory) : _memory(memory) { (void)Used(); }

        std::size_t Length() const { return Used() / sizeof(T); }
        std::size_t Capacity() const { return _memory.ReservedCapacity() / sizeof(T); }
        std::size_t SpareCapacity() const { return Capacity() - Length(); }

        void SetCapacity(std::size_t capacity) requires CResizableDirectMemory<TMemory>
        {
            const auto bytes = End(0, capacity);
            const auto used = Used();
            if (bytes < used) throw CapacityBelowUsedException(bytes, used);
            _memory.SetCapacity(bytes);
        }

        void ReserveExact(std::size_t additional) requires CResizableDirectMemory<TMemory>
        {
            const auto end = End(Used(), additional);
            if (end > _memory.ReservedCapacity()) SetCapacity(end / sizeof(T));
        }

        void ResizeWith(std::size_t length, std::function<T(std::size_t)> factory)
        {
            if (!factory) throw std::invalid_argument("A growth factory is required.");
            const auto current = Length();
            if (length > current) GrowWith(length - current, std::move(factory));
            else Truncate(length);
        }

        void ResizeZeroed(std::size_t length)
        {
            const auto current = Length();
            if (length > current) GrowZeroed(length - current);
            else Truncate(length);
        }

        std::span<T> AsSpan() { return {static_cast<T*>(_memory.Pointer()), Length()}; }
        std::span<T> Slice(std::size_t start, std::size_t length)
        {
            const auto available = Length();
            if (start > available || length > available - start) throw std::out_of_range("Invalid typed slice.");
            auto* pointer = static_cast<T*>(_memory.Pointer());
            return {start == 0 ? pointer : pointer + start, length};
        }

        void GrowFilled(std::size_t count, T value)
        {
            const auto start = Used();
            const auto end = End(start, count);
            if (count == 0) return;
            const std::span<std::byte> tail{ReserveTail(start, end), end - start};
            for (std::size_t i = 0; i < count; ++i)
                std::memcpy(tail.subspan(i * sizeof(T), sizeof(T)).data(), &value, sizeof(T));
            _memory.Resize(end);
        }

        void GrowZeroed(std::size_t count)
        {
            const auto start = Used();
            const auto end = End(start, count);
            if (count == 0) return;
            auto* tail = ReserveTail(start, end);
            if constexpr (requires { _memory.IsFileMapping(); })
            {
                if (_memory.IsFileMapping())
                {
                    // Avoid dirtying sparse holes, including space reserved before growth.
                    std::span<std::byte> bytes{tail, end - start};
                    while (!bytes.empty())
                    {
                        const auto chunk = bytes.first((std::min)(bytes.size(), std::size_t{4096}));
                        if (std::ranges::any_of(chunk, [](auto b) { return b != std::byte{}; }))
                            std::ranges::fill(chunk, std::byte{});
                        bytes = bytes.subspan(chunk.size());
                    }
                    _memory.Resize(end);
                    return;
                }
            }
            std::memset(tail, 0, end - start);
            _memory.Resize(end);
        }

        void GrowWith(std::size_t count, std::function<T(std::size_t)> factory)
        {
            if (!factory) throw std::invalid_argument("A growth factory is required.");
            const auto start = Used();
            const auto end = End(start, count);
            if (count == 0) return;
            const std::span<std::byte> tail{ReserveTail(start, end), end - start};
            const auto first = start / sizeof(T);
            for (std::size_t i = 0; i < count; ++i)
            {
                auto value = factory(first + i);
                if (Tail(start, end) != tail.data()) throw std::logic_error("The backing pointer moved during initialization.");
                std::memcpy(tail.subspan(i * sizeof(T), sizeof(T)).data(), &value, sizeof(T));
            }
            _memory.Resize(end);
        }

        void GrowFrom(std::span<const T> source)
        {
            const auto start = Used();
            const auto end = End(start, source.size());
            if (source.empty()) return;
            // Store an offset before reserving; the source can be a slice of this block.
            const auto address = reinterpret_cast<std::uintptr_t>(_memory.Pointer());
            const auto from = reinterpret_cast<std::uintptr_t>(source.data());
            const auto reserved = _memory.ReservedCapacity();
            const bool aliased = from >= address && from - address < reserved;
            const auto offset = aliased ? from - address : 0;
            if (aliased && source.size_bytes() > reserved - offset)
                throw std::out_of_range("The source extends beyond the backing memory.");
            const std::span<std::byte> tail{ReserveTail(start, end), end - start};
            const void* data = aliased ? static_cast<const void*>(static_cast<std::byte*>(_memory.Pointer()) + offset)
                                      : static_cast<const void*>(source.data());
            std::memmove(tail.data(), data, tail.size());
            _memory.Resize(end);
        }

        void Shrink(std::size_t count)
        {
            const auto length = Length();
            if (count > length) throw std::out_of_range("Cannot shrink beyond the initialized length.");
            _memory.Resize((length - count) * sizeof(T));
        }
        void Truncate(std::size_t length) { if (length < Length()) _memory.Resize(length * sizeof(T)); }
        void Clear() { Truncate(0); }
        void Resize(std::size_t length, T fill)
        {
            const auto current = Length();
            if (length < current) Truncate(length);
            else GrowFilled(length - current, fill);
        }
        void Reserve(std::size_t additional)
        {
            const auto start = Used();
            _memory.Reserve(End(start, additional) - start);
        }
        void ShrinkToFit() { (void)Used(); _memory.ShrinkToFit(); }
    };
}
