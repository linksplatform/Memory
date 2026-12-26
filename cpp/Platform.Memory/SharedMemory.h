#pragma once

#include <algorithm>
#include <functional>
#include <mutex>
#include <shared_mutex>
#include <span>
#include <stdexcept>
#include <type_traits>
#include <utility>
#include <vector>

#include "IRawMemory.h"

namespace Platform::Memory
{
    namespace Internal
    {
        template <typename T> inline constexpr bool IsSpan = false;
        template <typename T, std::size_t Extent> inline constexpr bool IsSpan<std::span<T, Extent>> = true;
    }

    // Share one wrapper and keep its backing storage alive. Callbacks run synchronously under
    // the lock and must not retain views or access the backing memory through another route.
    template <typename T, typename TMemory = IRawMemory<T>> requires std::is_trivially_copyable_v<T>
    class SharedMemory
    {
        TMemory& _memory;
        mutable std::shared_mutex _mutex;
        inline static thread_local std::vector<const SharedMemory*> _active;

        template <typename TLock> class Guard
        {
            TLock _lock;
        public:
            explicit Guard(const SharedMemory& self, bool tryOnly = false) : _lock(self._mutex, std::defer_lock)
            {
                if (std::ranges::find(_active, &self) != _active.end())
                    throw std::logic_error("A shared-memory callback must not reenter its wrapper.");
                if (tryOnly)
                {
                    if (!_lock.try_lock()) return;
                }
                else _lock.lock();
                _active.push_back(&self);
            }
            explicit operator bool() const { return _lock.owns_lock(); }
            ~Guard() { if (_lock.owns_lock()) _active.pop_back(); }
        };

        template <typename F> decltype(auto) Mutate(F&& action)
        {
            Guard<std::unique_lock<std::shared_mutex>> guard(*this);
            return std::invoke(std::forward<F>(action), _memory);
        }

        template <typename F, typename TSpan> static decltype(auto) Invoke(F&& callback, TSpan span)
        {
            using result = std::invoke_result_t<F, TSpan>;
            static_assert(!std::is_reference_v<result> && !std::is_pointer_v<result> && !Internal::IsSpan<std::remove_cv_t<result>>,
                "A callback must return an owned value, not a borrowed view.");
            return std::invoke(std::forward<F>(callback), span);
        }

    public:
        explicit SharedMemory(TMemory& memory) : _memory(memory) {}
        SharedMemory(const SharedMemory&) = delete;
        SharedMemory& operator=(const SharedMemory&) = delete;

        std::size_t Length() const
        {
            Guard<std::shared_lock<std::shared_mutex>> guard(*this);
            return _memory.Length();
        }
        template <typename F> bool TryRead(F&& callback) const
        {
            Guard<std::shared_lock<std::shared_mutex>> guard(*this, true);
            if (!guard) return false;
            Invoke(std::forward<F>(callback), std::span<const T>(_memory.AsSpan()));
            return true;
        }
        template <typename F> bool TryWrite(F&& callback)
        {
            Guard<std::unique_lock<std::shared_mutex>> guard(*this, true);
            if (!guard) return false;
            Invoke(std::forward<F>(callback), _memory.AsSpan());
            return true;
        }
        template <typename F> decltype(auto) Read(F&& callback) const
        {
            Guard<std::shared_lock<std::shared_mutex>> guard(*this);
            return Invoke(std::forward<F>(callback), std::span<const T>(_memory.AsSpan()));
        }
        template <typename F> decltype(auto) Read(std::size_t start, std::size_t length, F&& callback) const
        {
            Guard<std::shared_lock<std::shared_mutex>> guard(*this);
            return Invoke(std::forward<F>(callback), std::span<const T>(_memory.Slice(start, length)));
        }
        template <typename F> decltype(auto) Write(F&& callback)
        {
            Guard<std::unique_lock<std::shared_mutex>> guard(*this);
            return Invoke(std::forward<F>(callback), _memory.AsSpan());
        }
        template <typename F> decltype(auto) Write(std::size_t start, std::size_t length, F&& callback)
        {
            Guard<std::unique_lock<std::shared_mutex>> guard(*this);
            return Invoke(std::forward<F>(callback), _memory.Slice(start, length));
        }
        void GrowFilled(std::size_t count, T value) { Mutate([&](auto& m) { m.GrowFilled(count, value); }); }
        void GrowZeroed(std::size_t count) { Mutate([&](auto& m) { m.GrowZeroed(count); }); }
        void GrowWith(std::size_t count, std::function<T(std::size_t)> factory)
        { Mutate([&](auto& m) { m.GrowWith(count, std::move(factory)); }); }
        void GrowFrom(std::span<const T> source) { Mutate([&](auto& m) { m.GrowFrom(source); }); }
        void Shrink(std::size_t count) { Mutate([&](auto& m) { m.Shrink(count); }); }
        void Truncate(std::size_t length) { Mutate([&](auto& m) { m.Truncate(length); }); }
        void Clear() { Mutate([](auto& m) { m.Clear(); }); }
        void Resize(std::size_t length, T fill) { Mutate([&](auto& m) { m.Resize(length, fill); }); }
        void Reserve(std::size_t additional) { Mutate([&](auto& m) { m.Reserve(additional); }); }
        void ShrinkToFit() { Mutate([](auto& m) { m.ShrinkToFit(); }); }
    };
}
