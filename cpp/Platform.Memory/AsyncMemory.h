#pragma once

#include <algorithm>
#include <condition_variable>
#include <functional>
#include <future>
#include <memory>
#include <mutex>
#include <queue>
#include <span>
#include <stdexcept>
#include <thread>
#include <utility>
#include <vector>

#include "RawMemory.h"
#include "SharedMemory.h"

namespace Platform::Memory
{
    // Both failures remain inspectable when initialization and its cleanup fail.
    class MemoryCleanupException : public std::runtime_error
    {
    public:
        const std::exception_ptr OperationException;
        const std::exception_ptr CleanupException;

        MemoryCleanupException(std::exception_ptr operation, std::exception_ptr cleanup)
            : std::runtime_error("Memory initialization and cleanup both failed."),
              OperationException(std::move(operation)), CleanupException(std::move(cleanup)) {}
    };

    // Owns its backend exclusively. Creation, queued operations and cleanup execute on one worker.
    // Results are owned copies; accepted requests drain before disposal completes.
    template <typename T> requires std::is_trivially_copyable_v<T>
    class AsyncMemory
    {
        std::mutex _mutex;
        std::condition_variable _changed;
        std::queue<std::function<void(IRawMemory<T>&)>> _requests;
        bool _accepting = true;
        std::function<void()> _flush;
        std::function<void()> _sync;
        std::promise<void> _ready;
        std::promise<void> _disposed;
        std::shared_future<void> _completion = _disposed.get_future().share();
        std::thread _worker;

        // Check the backend type directly. Keeping detection outside the nested factory
        // lambdas also makes optional operations reliable with MSVC's template instantiation.
        template <typename Storage> static void FlushStorage(Storage& storage)
        {
            if constexpr (requires(Storage& value) { value.Flush(); }) storage.Flush();
        }

        template <typename Storage> static void SyncStorage(Storage& storage)
        {
            if constexpr (requires(Storage& value) { value.Sync(); }) storage.Sync();
            else FlushStorage(storage);
        }

        template <typename Storage> static void CloseStorage(Storage& storage)
        {
            if constexpr (requires(Storage& value) { value.Close(); }) storage.Close();
        }

        void Process(IRawMemory<T>& memory)
        {
            _ready.set_value();
            for (;;)
            {
                std::function<void(IRawMemory<T>&)> request;
                {
                    std::unique_lock lock(_mutex);
                    _changed.wait(lock, [&] { return !_accepting || !_requests.empty(); });
                    if (_requests.empty()) break;
                    request = std::move(_requests.front());
                    _requests.pop();
                }
                request(memory);
            }
        }

        template <typename Run> explicit AsyncMemory(Run run)
        {
            auto ready = _ready.get_future();
            _worker = std::thread([this, run = std::move(run)]() mutable
            {
                try { run(*this); _disposed.set_value(); }
                catch (...)
                {
                    auto error = std::current_exception();
                    try { _ready.set_exception(error); } catch (const std::future_error&) {}
                    _disposed.set_exception(error);
                }
            });
            try { ready.get(); }
            catch (...) { _worker.join(); throw; }
        }

        template <typename F> auto Enqueue(F operation)
        {
            using result = std::invoke_result_t<F, IRawMemory<T>&>;
            auto task = std::make_shared<std::packaged_task<result(IRawMemory<T>&)>>(std::move(operation));
            auto future = task->get_future();
            {
                std::lock_guard lock(_mutex);
                if (!_accepting)
                {
                    std::promise<result> rejected;
                    auto failure = rejected.get_future();
                    rejected.set_exception(std::make_exception_ptr(std::logic_error("The asynchronous memory is disposed.")));
                    return failure;
                }
                _requests.emplace([task](IRawMemory<T>& memory) { (*task)(memory); });
            }
            _changed.notify_one();
            return future;
        }

    public:
        AsyncMemory(const AsyncMemory&) = delete;
        AsyncMemory& operator=(const AsyncMemory&) = delete;

        // Factory returns an owning smart pointer to resizable direct storage.
        template <typename Factory> static std::future<std::unique_ptr<AsyncMemory>> CreateAsync(Factory factory)
        {
            return std::async(std::launch::async, [factory = std::move(factory)]() mutable
            {
                return std::unique_ptr<AsyncMemory>(new AsyncMemory([factory = std::move(factory)](auto& self) mutable
                {
                    auto storage = factory();
                    if (!storage) throw std::logic_error("The memory factory returned null.");
                    using storage_type = typename decltype(storage)::element_type;
                    try
                    {
                        RawMemory<T, storage_type, IRawMemory<T>> memory(*storage);
                        self._flush = [&] { FlushStorage(*storage); };
                        self._sync = [&] { SyncStorage(*storage); };
                        self.Process(memory);
                    }
                    catch (...)
                    {
                        const auto operationError = std::current_exception();
                        try { CloseStorage(*storage); }
                        catch (...) { throw MemoryCleanupException(operationError, std::current_exception()); }
                        std::rethrow_exception(operationError);
                    }
                    CloseStorage(*storage);
                }));
            });
        }

        // Custom typed backend, with explicit cleanup and optional flushing on the same thread.
        template <typename Factory, typename Dispose, typename Flush>
        static std::future<std::unique_ptr<AsyncMemory>> CreateAsync(Factory factory, Dispose dispose, Flush flush)
        {
            return std::async(std::launch::async,
                [factory = std::move(factory), dispose = std::move(dispose), flush = std::move(flush)]() mutable
            {
                return std::unique_ptr<AsyncMemory>(new AsyncMemory(
                    [factory = std::move(factory), dispose = std::move(dispose), flush = std::move(flush)](auto& self) mutable
                {
                    auto memory = factory();
                    if (!memory) throw std::logic_error("The memory factory returned null.");
                    try
                    {
                        self._flush = [&] { std::invoke(flush, *memory); };
                        self.Process(*memory);
                    }
                    catch (...)
                    {
                        const auto operationError = std::current_exception();
                        try { std::invoke(dispose, *memory); }
                        catch (...) { throw MemoryCleanupException(operationError, std::current_exception()); }
                        std::rethrow_exception(operationError);
                    }
                    std::invoke(dispose, *memory);
                }));
            });
        }
        template <typename Factory, typename Dispose>
        static std::future<std::unique_ptr<AsyncMemory>> CreateAsync(Factory factory, Dispose dispose)
        { return CreateAsync(std::move(factory), std::move(dispose), [](auto&) {}); }

        // The callback must neither retain backend views nor wait for this worker.
        template <typename F> auto WithAsync(F operation)
        {
            using result = std::invoke_result_t<F&, IRawMemory<T>&>;
            static_assert(!std::is_reference_v<result> && !std::is_pointer_v<result> && !Internal::IsSpan<std::remove_cv_t<result>>,
                "A callback must return an owned value.");
            return Enqueue(std::move(operation));
        }

        auto GetLengthAsync() { return Enqueue([](auto& memory) { return memory.Length(); }); }
        auto ReadAsync(std::size_t start, std::size_t count)
        {
            return Enqueue([=](auto& memory)
            {
                auto values = memory.Slice(start, count);
                return std::vector<T>(values.begin(), values.end());
            });
        }
        // Copy input at submission, so the caller can release or reuse it immediately.
        auto WriteAsync(std::size_t start, std::span<const T> source)
        {
            return Enqueue([start, values = std::vector<T>(source.begin(), source.end())](auto& memory)
            {
                auto destination = memory.Slice(start, values.size());
                std::copy(values.begin(), values.end(), destination.begin());
            });
        }
        auto GrowAsync(std::size_t count, T fill = T{})
        { return Enqueue([=](auto& memory) { memory.GrowFilled(count, fill); }); }
        auto ResizeAsync(std::size_t length, T fill = T{})
        { return Enqueue([=](auto& memory) { memory.Resize(length, fill); }); }
        auto ReserveAsync(std::size_t additional)
        { return Enqueue([=](auto& memory) { memory.Reserve(additional); }); }
        auto ShrinkToFitAsync() { return Enqueue([](auto& memory) { memory.ShrinkToFit(); }); }
        auto ShrinkAsync(std::size_t count) { return Enqueue([=](auto& memory) { memory.Shrink(count); }); }
        auto GrowZeroedAsync(std::size_t count) { return Enqueue([=](auto& memory) { memory.GrowZeroed(count); }); }
        auto SyncAsync() { return Enqueue([this](auto&) { (_sync ? _sync : _flush)(); }); }
        auto FlushAsync() { return Enqueue([this](auto&) { _flush(); }); }

        std::shared_future<void> DisposeAsync()
        {
            { std::lock_guard lock(_mutex); _accepting = false; }
            _changed.notify_one();
            return _completion;
        }
        ~AsyncMemory()
        {
            DisposeAsync().wait();
            if (_worker.joinable()) _worker.join();
        }
    };
}
