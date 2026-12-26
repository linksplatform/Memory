#include "LegacyCapacity.h"
#include <Platform.Memory.h>
#include <gtest/gtest.h>
#include <array>
#include <atomic>
#include <thread>
#include <type_traits>
#include <vector>

namespace Platform::Memory::Tests
{
    TEST(TranslationParity, ExactCapacitySkipsGrowthStepAndKeepsElementsInitialized)
    {
        HeapResizableDirectMemory storage;
        storage.GrowthStep(8192);
        storage.ShrinkToFit();
        auto values = AsRawMemory<int>(storage);
        values.ReserveExact(3);
        EXPECT_EQ(3u, values.Capacity());
        values.ResizeWith(2, [](std::size_t index) { return static_cast<int>(index) + 1; });
        EXPECT_EQ(1u, values.SpareCapacity());
        EXPECT_THROW(values.SetCapacity(1), CapacityBelowUsedException);
        values.ResizeZeroed(1);
        values.ResizeZeroed(3);
        EXPECT_EQ((std::vector<int>{1, 0, 0}), std::vector<int>(values.AsSpan().begin(), values.AsSpan().end()));
        values.ResizeWith(1, [](std::size_t) -> int { throw std::logic_error("unexpected growth"); });
        values.SetCapacity(1);
        EXPECT_EQ(1u, values.Capacity());

        TemporaryFileMappedResizableDirectMemory mapped;
        auto bytes = AsRawMemory<unsigned char>(mapped);
        bytes.GrowFilled(8193, 42);
        bytes.Truncate(1);
        bytes.GrowZeroed(8192);
        EXPECT_EQ(42, bytes.AsSpan()[0]);
        EXPECT_EQ(0, bytes.AsSpan()[8192]);
    }

    TEST(TranslationParity, BorrowedSliceIsFixedAndSharesItsBackingArray)
    {
        std::array<int, 4> source{1, 2, 3, 4};
        ArrayMemoryAsDirectMemoryAdapter<int> view(std::span<int>{source}.subspan(1, 2));
        auto values = AsRawMemory<int>(view);
        values.Clear();
        values.GrowFilled(2, 7);
        EXPECT_THROW(values.GrowZeroed(1), OverGrowException);
        EXPECT_EQ((std::array<int, 4>{1, 7, 7, 4}), source);
    }

    TEST(TranslationParity, CustomAllocatorRetainsOwnershipAndRollsBackFailedGrowth)
    {
        std::vector<std::byte> buffer(HeapResizableDirectMemory::MinimumCapacity + 512);
        std::pmr::monotonic_buffer_resource pool(buffer.data(), buffer.size(), std::pmr::null_memory_resource());
        ConfigurableHeapResizableDirectMemory<> storage(1, HeapMemoryInitialization::Zero, 64, &pool);
        auto values = AsRawMemory<int>(storage);
        values.GrowFilled(1, 17);
        values.SetCapacity(16);
        auto copy = storage;
        EXPECT_NE(copy.Pointer(), storage.Pointer());
        EXPECT_EQ(17, AsRawMemory<int>(copy).AsSpan()[0]);
        EXPECT_THROW(values.SetCapacity(buffer.size()), AllocationException);
        EXPECT_EQ(16u, values.Capacity());
        EXPECT_EQ(17, values.AsSpan()[0]);
    }

    TEST(TranslationParity, BlankMappedPathsAreRejected)
    {
        for (const std::string path : {"", " \t\r\n", "\v\f"})
        {
            EXPECT_THROW(FileMappedResizableDirectMemory{path}, std::invalid_argument);
            // A regression can create a whitespace-named file on POSIX. Keep the probe tidy.
            std::error_code ignored;
            if (!path.empty()) std::filesystem::remove(path, ignored);
        }
    }

    TEST(TranslationParity, AlignedTypedGrowthInitializesReusedTailAndAliasedSource)
    {
        ConfigurableHeapResizableDirectMemory<> storage(4096, HeapMemoryInitialization::Uninitialized, 64);
        RawMemory<int, decltype(storage)> values(storage);
        values.GrowFilled(3, 42);
        values.Shrink(2);
        values.GrowZeroed(2);
        EXPECT_EQ((std::vector<int>{42, 0, 0}), std::vector<int>(values.AsSpan().begin(), values.AsSpan().end()));
        values.GrowWith(2, [](std::size_t index) { return static_cast<int>(index); });
        EXPECT_EQ(4, values.AsSpan()[4]);
        values.ShrinkToFit();
        values.GrowFrom(values.AsSpan());
        EXPECT_EQ(10u, values.Length());
        EXPECT_EQ(42, values.AsSpan()[5]);
        EXPECT_EQ(0u, reinterpret_cast<std::uintptr_t>(storage.Pointer()) % 64);
        EXPECT_THROW(values.GrowWith(2, [](std::size_t) -> int { throw std::runtime_error("factory"); }), std::runtime_error);
        EXPECT_EQ(10u, values.Length());
        EXPECT_THROW(values.Slice(10, 1), std::out_of_range);
    }

    TEST(TranslationParity, SharedCallbacksSerializeAndRejectRecursion)
    {
        HeapResizableDirectMemory storage;
        RawMemory<int, decltype(storage)> values(storage);
        SharedMemory<int, decltype(values)> shared(values);
        shared.GrowZeroed(1);
        EXPECT_TRUE(shared.TryWrite([](auto v) { v[0] = 0; }));
        EXPECT_TRUE(shared.TryRead([](auto v) { EXPECT_EQ(0, v[0]); }));
        shared.Write([&](auto)
        {
            std::thread contender([&]
            {
                EXPECT_FALSE(shared.TryRead([](auto) { ADD_FAILURE(); }));
                EXPECT_FALSE(shared.TryWrite([](auto) { ADD_FAILURE(); }));
            });
            contender.join();
        });
        std::vector<std::thread> writers;
        for (int i = 0; i < 4; ++i)
            writers.emplace_back([&] { for (int j = 0; j < 100; ++j) shared.Write([](std::span<int> v) { ++v[0]; }); });
        for (auto& writer : writers) writer.join();
        EXPECT_EQ(400, shared.Read([](std::span<const int> v) { return v[0]; }));
        shared.Read([&](std::span<const int>) { EXPECT_THROW(shared.Clear(), std::logic_error); });
        EXPECT_THROW(shared.Write([](std::span<int>) { throw std::runtime_error("callback"); }), std::runtime_error);
        EXPECT_EQ(1u, shared.Length());
    }

    TEST(TranslationParity, ReadOnlyMappingAndBulkFileArrays)
    {
        TemporaryFileMappedResizableDirectMemory temporary;
        const auto path = temporary.Path;
        const std::array<int, 3> input{3, 5, 8};
        temporary.Resize(sizeof(input));
        temporary.ShrinkToFit();
        {
            FileArrayMemory<int> file(path);
            file.Write(0, std::span<const int>(input));
            std::array<int, 3> output{};
            file.Read(0, std::span<int>(output));
            EXPECT_EQ(input, output);
            EXPECT_THROW(file.Read(1, std::span<int>(output)), std::out_of_range);
        }
        {
            FileMappedResizableDirectMemory reader(path.string(), FileAccess::Read);
            EXPECT_TRUE(reader.IsReadOnly());
            EXPECT_EQ(sizeof(input), reader.ReservedCapacity());
            EXPECT_EQ(8, reader.AsReadOnlySpan<int>()[2]);
            EXPECT_THROW(reader.Resize(0), std::logic_error);
            EXPECT_THROW((RawMemory<int, decltype(reader)>(reader)), std::logic_error);
            reader.Close();
            EXPECT_EQ(sizeof(input), std::filesystem::file_size(path));
        }
    }
    static_assert(!std::is_polymorphic_v<BasicNativeMapper<>>);
    static_assert(!std::is_polymorphic_v<BasicMemoryMappedFileMapper<>>);
    static_assert(std::derived_from<NativeMapper, IMapper>);
    static_assert(std::derived_from<MemoryMappedFileMapper, IMapper>);

    TEST(TranslationParity, ConcreteMappersWorkWithEitherMemoryDispatchMode)
    {
        TemporaryFileMappedResizableDirectMemoryWithMapper<BasicNativeMapper<>> writer(4096);
        static_assert(!std::is_polymorphic_v<decltype(writer)>);
        auto values = AsRawMemory<int>(writer);
        values.GrowFilled(2, 42);
        writer.Reserve(writer.ReservedCapacity());
        writer.Flush();
        writer.Close();

        FileMappedResizableDirectMemoryWithMapper<BasicMemoryMappedFileMapper<>, IResizableDirectMemory>
            reader(writer.Path.string(), FileAccess::Read);
        IResizableDirectMemory& memory = reader;
        ASSERT_EQ(2 * sizeof(int), memory.Size());
        EXPECT_EQ(42, AsReadOnlySpan<int>(memory)[1]);
    }

    class RecordingMapper : public NativeMapper
    {
    public:
        std::atomic<int> Flushes = 0;
        int Maps = 0;
        int Unmaps = 0;
        bool FailMap = false;
        bool FailAfterMap = false;
        bool FailFlush = false;
        FileMapping Map(NativeFileHandle file, std::size_t capacity, FileAccess access, void* address = nullptr) override
        {
            ++Maps;
            if (FailMap) throw std::runtime_error("injected mapping failure");
            auto view = NativeMapper::Map(file, capacity, access, address);
            if (std::exchange(FailAfterMap, false)) throw std::runtime_error("injected failure after mapping");
            return view;
        }
        void Unmap(FileMapping& mapping) noexcept override { ++Unmaps; NativeMapper::Unmap(mapping); }
        void Flush(const FileMapping& view, std::size_t offset, std::size_t length) override
        {
            if (FailFlush) throw std::runtime_error("injected flush failure");
            ++Flushes;
            NativeMapper::Flush(view, offset, length);
        }
        bool TryRemap(FileMapping&, std::size_t) override { return false; }
    };

    TEST(TranslationParity, MappingFailuresPreserveDataAndReportDiagnostics)
    {
        auto mapper = std::make_shared<RecordingMapper>();
        std::vector<std::string> events;
        TemporaryFileMappedResizableDirectMemory memory(4096, mapper,
            [&](const FileMappedMemoryLogEvent& event) { events.emplace_back(event.Operation); });
        auto values = AsRawMemory<int>(memory);
        values.GrowFilled(2, 17);
        auto* pointer = memory.Pointer();
        const auto capacity = memory.ReservedCapacity();
        mapper->FailMap = true;
        EXPECT_THROW(memory.Reserve(capacity), std::runtime_error);
        EXPECT_EQ(capacity, memory.ReservedCapacity());
        EXPECT_EQ(capacity, std::filesystem::file_size(memory.Path));
        EXPECT_EQ(pointer, memory.Pointer());
        EXPECT_EQ(17, values.AsSpan()[1]);
        EXPECT_NE(events.end(), std::ranges::find(events, "resize-failed"));
        mapper->FailMap = false;
        memory.Flush(1, 3);
        memory.Flush(capacity, 0);
        EXPECT_THROW(memory.Flush(capacity, 1), std::out_of_range);
        EXPECT_EQ(1, mapper->Flushes);
        memory.Sync();
        EXPECT_EQ(2, mapper->Flushes);
        memory.Close();
        EXPECT_EQ(8u, std::filesystem::file_size(memory.Path));
        EXPECT_EQ(2, mapper->Flushes); // Temporary mappings skip explicit flushing on close.
    }

    TEST(TranslationParity, PeriodicFlushCancellationFailureAndCloseAreObservable)
    {
        auto mapper = std::make_shared<RecordingMapper>();
        TemporaryFileMappedResizableDirectMemory memory(4096, mapper);
        std::stop_source cancelled;
        cancelled.request_stop();
        memory.FlushAsync(cancelled.get_token()).get();
        EXPECT_EQ(0, mapper->Flushes);
        memory.FlushAsync().get();
        EXPECT_EQ(1, mapper->Flushes);
        EXPECT_THROW(memory.FlushPeriodicallyAsync(std::chrono::milliseconds(0)), std::invalid_argument);
        mapper->FailFlush = true;
        auto periodic = memory.FlushPeriodicallyAsync(std::chrono::milliseconds(1));
        ASSERT_EQ(std::future_status::ready, periodic.wait_for(std::chrono::seconds(2)));
        EXPECT_THROW(periodic.get(), std::runtime_error);
        mapper->FailFlush = false;
        std::stop_source cancellation;
        auto cancelledTimer = memory.FlushPeriodicallyAsync(std::chrono::hours(1), cancellation.get_token());
        cancellation.request_stop();
        EXPECT_EQ(std::future_status::ready, cancelledTimer.wait_for(std::chrono::seconds(2)));
        memory.Close();
        cancelledTimer.get();
        EXPECT_THROW(memory.FlushAsync(), std::logic_error);
        EXPECT_THROW(memory.Flush(), std::logic_error);

        TemporaryFileMappedResizableDirectMemory another;
        auto stopped = another.FlushPeriodicallyAsync(std::chrono::hours(1));
        another.Close();
        EXPECT_EQ(std::future_status::ready, stopped.wait_for(std::chrono::seconds(0)));
        stopped.get();
    }

    TEST(TranslationParity, FailedMappingAfterFileGrowthRestoresFileLength)
    {
        auto mapper = std::make_shared<RecordingMapper>();
        TemporaryFileMappedResizableDirectMemory storage(4096, mapper);
        auto values = AsRawMemory<int>(storage);
        values.GrowFilled(2, 42);
        const auto capacity = storage.ReservedCapacity();
        mapper->FailAfterMap = true;
        EXPECT_THROW(storage.Reserve(capacity), std::runtime_error);
        EXPECT_EQ(capacity, storage.ReservedCapacity());
        EXPECT_EQ(capacity, std::filesystem::file_size(storage.Path));
        EXPECT_EQ(2u, values.Length());
        EXPECT_EQ(42, values.AsSpan()[1]);
        storage.Reserve(capacity);
        EXPECT_EQ(42, values.AsSpan()[0]);
    }

    TEST(TranslationParity, ReadOnlyEmptyAndPartialViewsPreserveBytes)
    {
        TemporaryFileMappedResizableDirectMemory owner;
        owner.Close();
        const auto path = owner.Path.string();
        {
            FileMappedResizableDirectMemory empty(path, FileAccess::Read);
            EXPECT_EQ(nullptr, empty.Pointer());
            EXPECT_EQ(0u, empty.Size());
            EXPECT_TRUE(empty.AsReadOnlySpan<int>().empty());
            empty.Sync();
        }
        {
            std::ofstream file(path, std::ios::binary);
            const std::array<char, 5> bytes{1, 2, 3, 4, 5};
            file.write(bytes.data(), bytes.size());
        }
        {
            BasicFileMappedResizableDirectMemory<IResizableDirectMemory> readOnly(path, std::make_shared<NativeMapper>(), FileAccess::Read);
            IResizableDirectMemory& memory = readOnly;
            EXPECT_TRUE(memory.IsReadOnly());
            EXPECT_EQ(5u, memory.ReservedCapacity());
            EXPECT_EQ(1u, readOnly.AsReadOnlySpan<int>().size());
            EXPECT_EQ(5, readOnly.AsReadOnlySpan<unsigned char>()[4]);
            EXPECT_TRUE(memory.TryGrow(0));
            EXPECT_FALSE(memory.TryGrow(1));
            EXPECT_THROW(memory.Resize(0), std::logic_error);
            EXPECT_THROW(readOnly.AsReadOnlySpan<int>(1, 1), std::invalid_argument);
            readOnly.Flush(1, 3);
        }
        EXPECT_EQ(5u, std::filesystem::file_size(path));
    }

    TEST(TranslationParity, NativeMappedTypedGrowthAndSharedRanges)
    {
        TemporaryFileMappedResizableDirectMemory storage(4096, std::make_shared<NativeMapper>());
        RawMemory<int, decltype(storage), IRawMemory<int>> values(storage);
        IRawMemory<int>& dynamic = values;
        SharedMemory<int> shared(dynamic);
        shared.GrowWith(3, [](std::size_t i) { return static_cast<int>(i + 1); });
        shared.Write(1, 2, [](std::span<int> v) { v[0] = 20; });
        auto snapshot = shared.Read(0, 3, [](std::span<const int> v) { return std::vector<int>(v.begin(), v.end()); });
        EXPECT_EQ((std::vector<int>{1, 20, 3}), snapshot);
        shared.Reserve(storage.ReservedCapacity());
        shared.GrowFrom(snapshot);
        shared.Resize(7, 9);
        shared.Truncate(4);
        shared.Shrink(1);
        shared.ShrinkToFit();
        EXPECT_EQ(12u, storage.ReservedCapacity());
        EXPECT_THROW(shared.Read(3, 1, [](auto) {}), std::out_of_range);
        shared.Clear();
        EXPECT_EQ(0u, shared.Length());
    }

    TEST(TranslationParity, ClosedMappingsRejectTypedAccess)
    {
        TemporaryFileMappedResizableDirectMemory storage;
        auto values = AsRawMemory<int>(storage);
        values.GrowFilled(2, 42);
        storage.Close();
        EXPECT_THROW(values.AsSpan(), std::logic_error);
        EXPECT_THROW(values.GrowFilled(1, 0), std::logic_error);
        EXPECT_THROW(AsRawMemory<int>(storage), std::logic_error);
        EXPECT_THROW(storage.AsReadOnlySpan<int>(), std::logic_error);
        EXPECT_THROW(storage.AsReadOnlySpan<int>(sizeof(int), 0), std::logic_error);
    }

    TEST(TranslationParity, AlignedCopyMoveAndCapacityErrors)
    {
        using Heap = ConfigurableHeapResizableDirectMemory<>;
        EXPECT_THROW((Heap(4096, HeapMemoryInitialization::Zero, 3)), std::invalid_argument);
        Heap source(4096, HeapMemoryInitialization::Zero, 64);
        source.Resize(7);
        static_cast<unsigned char*>(source.Pointer())[6] = 99;
        Heap copy(source);
        Heap target(4096, HeapMemoryInitialization::Zero, 128);
        target = copy;
        EXPECT_EQ(64u, target.Alignment());
        target.ShrinkToFit();
        EXPECT_EQ(0u, reinterpret_cast<std::uintptr_t>(target.Pointer()) % 64);
        EXPECT_EQ(99, static_cast<unsigned char*>(target.Pointer())[6]);
        target.Resize(0);
        target.ShrinkToFit();
        target.Resize(17);
        EXPECT_EQ(0u, reinterpret_cast<std::uintptr_t>(target.Pointer()) % 64);
        Heap moved(std::move(target));
        EXPECT_EQ(nullptr, target.Pointer());
        EXPECT_EQ(64u, moved.Alignment());
        EXPECT_THROW(moved.Reserve((std::numeric_limits<std::size_t>::max)()), CapacityOverflowException);
        EXPECT_FALSE(moved.TryGrow(moved.ReservedCapacity()));
        try { SetLegacyReservation(moved, 1); FAIL(); }
        catch (const CapacityBelowUsedException& error)
        {
            EXPECT_EQ(1u, error.RequestedCapacity);
            EXPECT_EQ(17u, error.UsedCapacity);
        }
        try { SetLegacySize(moved, 18); FAIL(); }
        catch (const OverGrowException& error)
        {
            EXPECT_EQ(1u, error.ToGrow);
            EXPECT_EQ(0u, error.Available);
        }
    }

    TEST(TranslationParity, FileArrayConcurrentRangesAndEmptyOperations)
    {
        TemporaryFileMappedResizableDirectMemory owner;
        owner.Close();
        FileArrayMemory<int> memory(owner.Path);
        memory.Write(100, std::span<const int>{});
        EXPECT_EQ(0u, memory.Size());
        std::vector<std::thread> writers;
        for (int i = 0; i < 4; ++i)
            writers.emplace_back([&, i]
            {
                const std::array<int, 2> values{i, i};
                memory.Write(static_cast<std::size_t>(i) * 2, values);
            });
        for (auto& writer : writers) writer.join();
        std::array<int, 8> result{};
        memory.Read(0, result);
        EXPECT_EQ((std::array<int, 8>{0, 0, 1, 1, 2, 2, 3, 3}), result);
        memory.Read(8, std::span<int>{});
        EXPECT_THROW(memory.Read(9, std::span<int>{}), std::out_of_range);
        EXPECT_THROW(memory.Write((std::numeric_limits<std::size_t>::max)(), result), std::out_of_range);
    }

    TEST(TranslationParity, AsynchronousMemoryOrdersRequestsAndDrainsBeforeDisposal)
    {
        auto memory = AsyncMemory<int>::CreateAsync([] { return std::make_unique<HeapResizableDirectMemory>(); }).get();
        auto growth = memory->GrowAsync(3, 7);
        std::array<int, 2> input{2, 4};
        auto write = memory->WriteAsync(1, input);
        input.fill(99);
        auto read = memory->ReadAsync(0, 3);
        auto badRead = memory->ReadAsync(3, 1);
        auto reserve = memory->ReserveAsync(20);
        auto resize = memory->ResizeAsync(2);
        memory->ShrinkAsync(1).get();
        memory->GrowZeroedAsync(1).get();
        EXPECT_EQ((std::vector<int>{7, 0}), memory->ReadAsync(0, 2).get());
        memory->SyncAsync().get();
        auto shrink = memory->ShrinkToFitAsync();
        auto length = memory->GetLengthAsync();
        auto flush = memory->FlushAsync();
        auto disposed = memory->DisposeAsync();
        growth.get(); write.get(); reserve.get(); resize.get(); shrink.get(); flush.get();
        EXPECT_EQ((std::vector<int>{7, 2, 4}), read.get());
        EXPECT_THROW(badRead.get(), std::out_of_range);
        EXPECT_EQ(2u, length.get());
        disposed.get();
        memory->DisposeAsync().get();
        EXPECT_THROW(memory->GrowAsync(1).get(), std::logic_error);
        EXPECT_THROW(AsyncMemory<int>::CreateAsync([]() -> std::unique_ptr<HeapResizableDirectMemory>
            { throw std::runtime_error("factory"); }).get(), std::runtime_error);
    }

    struct AsyncLifecycle
    {
        std::thread::id FactoryThread, FlushThread, CloseThread, DestructionThread;
        int Flushes = 0;
        int Closes = 0;
        bool FailClose = false;
    };

    class ObservedAsyncHeap : public ResizableDirectMemoryBase<ObservedAsyncHeap, IResizableDirectMemory>
    {
        std::shared_ptr<AsyncLifecycle> _state;
        HeapResizableDirectMemory _storage;
    public:
        explicit ObservedAsyncHeap(std::shared_ptr<AsyncLifecycle> state) : _state(std::move(state)) {}
        void OnReservedCapacityChanged(std::size_t, std::size_t capacity)
        {
            SetLegacyReservation(_storage, capacity);
            Pointer() = _storage.Pointer();
        }
        void Flush() override { ++_state->Flushes; _state->FlushThread = std::this_thread::get_id(); }
        void Close() override
        {
            ++_state->Closes;
            _state->CloseThread = std::this_thread::get_id();
            if (_state->FailClose) throw std::runtime_error("cleanup");
        }
        ~ObservedAsyncHeap() override { _state->DestructionThread = std::this_thread::get_id(); }
    };

    TEST(TranslationParity, AsyncFactoryInterfaceAndCleanupStayOnWorker)
    {
        auto state = std::make_shared<AsyncLifecycle>();
        auto memory = AsyncMemory<int>::CreateAsync([state]() -> std::unique_ptr<IResizableDirectMemory>
        {
            state->FactoryThread = std::this_thread::get_id();
            return std::make_unique<ObservedAsyncHeap>(state);
        }).get();
        memory->GrowAsync(1, 42).get();
        EXPECT_EQ(state->FactoryThread, memory->WithAsync([](auto& values)
        {
            values.GrowFrom(values.AsSpan());
            return std::this_thread::get_id();
        }).get());
        EXPECT_EQ((std::vector<int>{42, 42}), memory->ReadAsync(0, 2).get());
        memory->SyncAsync().get();
        memory->FlushAsync().get();
        memory->DisposeAsync().get();
        EXPECT_EQ(2, state->Flushes);
        EXPECT_EQ(1, state->Closes);
        EXPECT_NE(std::this_thread::get_id(), state->FactoryThread);
        EXPECT_EQ(state->FactoryThread, state->FlushThread);
        EXPECT_EQ(state->FactoryThread, state->CloseThread);
        EXPECT_EQ(state->FactoryThread, state->DestructionThread);
    }

    TEST(TranslationParity, AsyncInitializationRetainsBothErrorsAndDisposalReportsFailure)
    {
        auto state = std::make_shared<AsyncLifecycle>();
        state->FailClose = true;
        auto factory = [state](bool invalid) -> std::unique_ptr<IResizableDirectMemory>
        {
            state->FactoryThread = std::this_thread::get_id();
            auto storage = std::make_unique<ObservedAsyncHeap>(state);
            if (invalid) storage->Resize(1); // Incomplete int causes typed adapter initialization to fail.
            return storage;
        };
        try
        {
            AsyncMemory<int>::CreateAsync([&] { return factory(true); }).get();
            FAIL();
        }
        catch (const MemoryCleanupException& error)
        {
            EXPECT_THROW(std::rethrow_exception(error.OperationException), std::logic_error);
            EXPECT_THROW(std::rethrow_exception(error.CleanupException), std::runtime_error);
        }
        EXPECT_EQ(1, state->Closes);
        EXPECT_EQ(state->FactoryThread, state->DestructionThread);

        auto memory = AsyncMemory<int>::CreateAsync([&] { return factory(false); }).get();
        EXPECT_THROW(memory->DisposeAsync().get(), std::runtime_error);
        EXPECT_THROW(memory->DisposeAsync().get(), std::runtime_error);
        EXPECT_EQ(2, state->Closes);
        EXPECT_EQ(state->FactoryThread, state->DestructionThread);
    }

    TEST(TranslationParity, CustomAsyncBackendUsesWorkerCallbacks)
    {
        struct OwnedTypedMemory
        {
            std::shared_ptr<AsyncLifecycle> State;
            HeapResizableDirectMemory Storage;
            RawMemory<int, HeapResizableDirectMemory, IRawMemory<int>> Values;
            explicit OwnedTypedMemory(std::shared_ptr<AsyncLifecycle> state) : State(std::move(state)), Values(Storage) {}
            ~OwnedTypedMemory() { State->DestructionThread = std::this_thread::get_id(); }
        };
        for (bool withFlush : {false, true})
        {
            auto state = std::make_shared<AsyncLifecycle>();
            auto factory = [state]() -> std::shared_ptr<IRawMemory<int>>
            {
                state->FactoryThread = std::this_thread::get_id();
                auto owner = std::make_shared<OwnedTypedMemory>(state);
                return {owner, &owner->Values};
            };
            auto dispose = [state](auto&)
            {
                ++state->Closes;
                state->CloseThread = std::this_thread::get_id();
            };
            auto flush = [state](auto&)
            {
                ++state->Flushes;
                state->FlushThread = std::this_thread::get_id();
            };
            auto memory = withFlush ? AsyncMemory<int>::CreateAsync(factory, dispose, flush).get()
                                    : AsyncMemory<int>::CreateAsync(factory, dispose).get();
            memory->GrowAsync(1, 42).get();
            EXPECT_EQ((std::vector<int>{42}), memory->ReadAsync(0, 1).get());
            memory->FlushAsync().get();
            memory->DisposeAsync().get();
            EXPECT_EQ(withFlush ? 1 : 0, state->Flushes);
            EXPECT_EQ(1, state->Closes);
            EXPECT_EQ(state->FactoryThread, state->CloseThread);
            EXPECT_EQ(state->FactoryThread, state->DestructionThread);
            if (withFlush)
            {
                EXPECT_EQ(state->FactoryThread, state->FlushThread);
            }
        }
    }

}
