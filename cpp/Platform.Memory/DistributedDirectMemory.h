#pragma once

#include <algorithm>
#include <concepts>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <functional>
#include <limits>
#include <memory>
#include <ranges>
#include <span>
#include <stdexcept>
#include <string>
#include <type_traits>
#include <utility>
#include <vector>

#include "FileMappedResizableDirectMemory.h"

namespace Platform::Memory
{
    // One logical array over independently allocated segments. Reacquire references and spans after
    // growth or truncation, including a failed resize that could remap a segment. Synchronize callers
    // that mutate the same array and leave its structure unchanged inside callbacks.
    template <typename T, typename TSegment = FileMappedResizableDirectMemory>
        requires std::is_trivially_copyable_v<T> && std::copyable<T>
    class DistributedDirectMemory
    {
    public:
        using Segment = TSegment;
        using Segments = std::vector<std::unique_ptr<Segment>>;
        using SegmentFactory = std::function<std::unique_ptr<Segment>(std::size_t)>;

        DistributedDirectMemory(std::size_t segmentLength, SegmentFactory factory)
            : _segmentLength(segmentLength), _factory(std::move(factory))
        {
            if (_segmentLength == 0 || _segmentLength > MaxSegmentLength || !_factory)
            {
                throw std::invalid_argument("Supply a valid segment length and factory.");
            }
        }

        static std::pair<std::size_t, std::size_t> Locate(std::size_t index, std::size_t segmentLength)
        {
            if (segmentLength == 0)
            {
                throw std::invalid_argument("Segments must hold at least one element.");
            }
            return {index / segmentLength, index % segmentLength};
        }

        static DistributedDirectMemory FromSegments(std::size_t segmentLength,
            Segments segments, SegmentFactory factory)
        {
            DistributedDirectMemory memory(segmentLength, std::move(factory));
            while (!segments.empty() && segments.back() && segments.back()->UsedCapacity() == 0)
            {
                segments.pop_back();
            }
            for (std::size_t i = 0; i < segments.size(); ++i)
            {
                if (!segments[i])
                {
                    throw std::invalid_argument("A segment is missing.");
                }
                RequireWritable(*segments[i]);
                const auto bytes = segments[i]->UsedCapacity();
                const auto length = bytes / sizeof(T);
                if (bytes % sizeof(T) != 0 || length > segmentLength ||
                    (i + 1 < segments.size() && length != segmentLength))
                {
                    throw std::invalid_argument("Supply whole elements and fill every segment before the last.");
                }
            }
            if (!segments.empty() && segments.size() - 1 >
                ((std::numeric_limits<std::size_t>::max)() - segments.back()->UsedCapacity() / sizeof(T)) / segmentLength)
            {
                throw std::length_error("The logical length exceeds the supported maximum.");
            }
            memory._segments = std::move(segments);
            return memory;
        }

        // Files are placed round-robin, including on separate drives or file shares that support writable mapping.
        static DistributedDirectMemory CreateFileBacked(std::size_t segmentLength,
            std::vector<std::filesystem::path> paths, std::string prefix)
            requires std::same_as<Segment, FileMappedResizableDirectMemory>
        {
            return DistributedDirectMemory(segmentLength, MakeFactory(FilePaths(std::move(paths), std::move(prefix))));
        }

        // Reopens the file set using its recorded logical length and original placement and element type.
        static DistributedDirectMemory OpenFiles(std::size_t segmentLength, std::vector<std::filesystem::path> paths,
            std::string prefix, std::size_t length)
            requires std::same_as<Segment, FileMappedResizableDirectMemory>
        {
            const FilePaths files(std::move(paths), std::move(prefix));
            DistributedDirectMemory memory(segmentLength, MakeFactory(files));
            const auto count = memory.RequiredSegmentCount(length);
            for (std::size_t i = 0; i < count; ++i)
            {
                const auto path = files(i);
                const auto elements = (std::min)(segmentLength, length - i * segmentLength);
                if (std::filesystem::file_size(path) != elements * sizeof(T))
                {
                    throw std::runtime_error("The segment file does not match the recorded length.");
                }
                memory._segments.push_back(std::make_unique<Segment>(path.string()));
            }
            return memory;
        }

        std::pair<Segments, SegmentFactory> IntoParts() &&
        {
            CheckMutation();
            return {std::move(_segments), std::move(_factory)};
        }

        const SegmentFactory& Factory() const { return _factory; }

        void SetFactory(SegmentFactory factory)
        {
            CheckMutation();
            if (!factory)
            {
                throw std::invalid_argument("Supply a factory for new segments.");
            }
            _factory = std::move(factory);
        }

        std::size_t SegmentLength() const { return _segmentLength; }
        std::size_t SegmentCount() const { return _segments.size(); }

        std::size_t Length() const
        {
            return _segments.empty() ? 0
                : (_segments.size() - 1) * _segmentLength + _segments.back()->UsedCapacity() / sizeof(T);
        }

        bool IsEmpty() const { return Length() == 0; }

        const Segment& GetSegment(std::size_t index) const { return *_segments.at(index); }

        // The visitor may call backend-specific methods while preserving the segment's length and ownership.
        template <typename TAction>
        decltype(auto) WithSegment(std::size_t index, TAction&& action)
        {
            Mutation mutation(*this);
            return std::invoke(std::forward<TAction>(action), *_segments.at(index));
        }

        T* Get(std::size_t index) { return Find(*this, index); }
        const T* Get(std::size_t index) const { return Find(*this, index); }

        T& operator[](std::size_t index) { return At(*this, index); }
        const T& operator[](std::size_t index) const { return At(*this, index); }

        std::span<T> Chunk(std::size_t index)
        {
            auto& segment = *_segments.at(index);
            return {Address<T>(segment), segment.UsedCapacity() / sizeof(T)};
        }

        std::span<const T> Chunk(std::size_t index) const
        {
            const auto& segment = GetSegment(index);
            return {Address<const T>(segment), segment.UsedCapacity() / sizeof(T)};
        }

        auto Chunks()
        {
            return std::views::iota(std::size_t{0}, SegmentCount()) |
                std::views::transform([this](std::size_t index) { return Chunk(index); });
        }

        auto Chunks() const
        {
            return std::views::iota(std::size_t{0}, SegmentCount()) |
                std::views::transform([this](std::size_t index) { return Chunk(index); });
        }

        auto Elements()
        {
            return std::views::iota(std::size_t{0}, Length()) |
                std::views::transform([this](std::size_t index) -> T& { return (*this)[index]; });
        }

        auto Elements() const
        {
            return std::views::iota(std::size_t{0}, Length()) |
                std::views::transform([this](std::size_t index) -> const T& { return (*this)[index]; });
        }

        // The initializer fills one writable chunk and receives its offset relative to this append.
        // On error the chunks committed earlier remain part of the array.
        template <typename TInitializer>
        void GrowSegments(std::size_t count, TInitializer&& initialize)
        {
            Mutation mutation(*this);
            const auto length = Length();
            if (count > (std::numeric_limits<std::size_t>::max)() - length)
            {
                throw std::length_error("The logical length exceeds the supported maximum.");
            }
            RequiredSegmentCount(length + count);
            std::size_t done = 0;
            while (done < count)
            {
                const auto offset = (length + done) % _segmentLength;
                if (offset == 0)
                {
                    auto segment = _factory(_segments.size());
                    if (!segment || segment->UsedCapacity() != 0)
                    {
                        throw std::invalid_argument("The factory must create an empty segment.");
                    }
                    RequireWritable(*segment);
                    _segments.push_back(std::move(segment));
                }
                auto& segment = *_segments.back();
                const auto take = (std::min)(count - done, _segmentLength - offset);
                try
                {
                    segment.Reserve(take * sizeof(T));
                    std::invoke(initialize, std::span<T>(Address<T>(segment) + offset, take), done);
                    segment.Resize((offset + take) * sizeof(T));
                }
                catch (...)
                {
                    if (offset == 0)
                    {
                        _segments.pop_back();
                    }
                    throw;
                }
                done += take;
            }
        }

        void GrowFilled(std::size_t count, T value)
        {
            GrowSegments(count, [&value](std::span<T> chunk, std::size_t)
            {
                std::ranges::fill(chunk, value);
            });
        }

        template <typename TValueFactory>
        void GrowWith(std::size_t count, TValueFactory&& factory)
        {
            const auto start = Length();
            GrowSegments(count, [&](std::span<T> chunk, std::size_t offset)
            {
                for (auto& element : chunk)
                {
                    element = std::invoke(factory, start + offset++);
                }
            });
        }

        // Appends a copy of the source, which can include initialized elements of this array.
        void GrowFrom(std::span<const T> source)
        {
            auto bytes = std::as_bytes(source);
            std::vector<std::byte> saved;
            if (Length() % _segmentLength != 0 && !source.empty())
            {
                const auto& last = *_segments.back();
                const auto offset = reinterpret_cast<std::uintptr_t>(bytes.data()) -
                    reinterpret_cast<std::uintptr_t>(last.Pointer());
                if (offset < last.UsedCapacity())
                {
                    saved.assign(bytes.begin(), bytes.end());
                    bytes = saved;
                }
            }
            GrowSegments(source.size(), [bytes](std::span<T> chunk, std::size_t offset)
            {
                const auto part = bytes.subspan(offset * sizeof(T), chunk.size_bytes());
                std::memcpy(chunk.data(), part.data(), part.size());
            });
        }

        // The element type must support an all-bits-zero representation.
        void GrowZeroed(std::size_t count)
        {
            GrowSegments(count, [](std::span<T> chunk, std::size_t)
            {
                std::memset(static_cast<void*>(chunk.data()), 0, chunk.size_bytes());
            });
        }

        void Push(T value) { GrowFilled(1, value); }

        void Shrink(std::size_t count)
        {
            const auto length = Length();
            if (count > length)
            {
                throw std::out_of_range("Cannot remove more elements than the array contains.");
            }
            Truncate(length - count);
        }

        void Truncate(std::size_t length)
        {
            Mutation mutation(*this);
            const auto current = Length();
            if (length >= current)
            {
                return;
            }
            const auto count = RequiredSegmentCount(length);
            while (_segments.size() > count)
            {
                _segments.back()->Resize(0);
                auto removed = std::move(_segments.back());
                _segments.pop_back();
                if constexpr (std::same_as<Segment, FileMappedResizableDirectMemory>)
                {
                    removed->Close();
                }
            }
            if (count != 0)
            {
                _segments.back()->Resize((length - (count - 1) * _segmentLength) * sizeof(T));
            }
        }

        void Clear() { Truncate(0); }

    private:
        static constexpr auto MaxSegmentLength = static_cast<std::size_t>((std::numeric_limits<std::ptrdiff_t>::max)()) / sizeof(T);

        std::size_t _segmentLength;
        SegmentFactory _factory;
        Segments _segments;
        bool _changing = false;

        static void RequireWritable(const Segment& segment)
        {
            if constexpr (requires { segment.IsReadOnly(); })
            {
                if (segment.IsReadOnly())
                {
                    throw std::invalid_argument("Distributed memory requires writable segments.");
                }
            }
        }

        void CheckMutation() const
        {
            if (_changing)
            {
                throw std::logic_error("The array cannot be changed from a segment callback.");
            }
        }

        class Mutation
        {
        public:
            explicit Mutation(DistributedDirectMemory& memory) : _memory(memory)
            {
                _memory.CheckMutation();
                _memory._changing = true;
            }

            ~Mutation() { _memory._changing = false; }

        private:
            DistributedDirectMemory& _memory;
        };

        std::size_t RequiredSegmentCount(std::size_t length) const
        {
            const auto count = length == 0 ? 0 : (length - 1) / _segmentLength + 1;
            if (count > _segments.max_size())
            {
                throw std::length_error("The segment count exceeds the supported maximum.");
            }
            return count;
        }

        template <typename U, typename TBacking>
        static U* Address(TBacking& backing)
        {
            const auto address = reinterpret_cast<std::uintptr_t>(backing.Pointer());
            if (address == 0 || address % alignof(T) != 0)
            {
                throw std::invalid_argument("The segment does not provide correctly aligned storage.");
            }
            return static_cast<U*>(backing.Pointer());
        }

        template <typename TSelf>
        static auto Find(TSelf& self, std::size_t index)
        {
            using Element = std::conditional_t<std::is_const_v<TSelf>, const T, T>;
            if (index >= self.Length())
            {
                return static_cast<Element*>(nullptr);
            }
            const auto [segment, offset] = Locate(index, self._segmentLength);
            return self.Chunk(segment).data() + offset;
        }

        template <typename TSelf>
        static decltype(auto) At(TSelf& self, std::size_t index)
        {
            if (auto* element = Find(self, index))
            {
                return *element;
            }
            throw std::out_of_range("The element index is outside the array.");
        }

        class FilePaths
        {
        public:
            FilePaths(std::vector<std::filesystem::path> paths, std::string prefix)
                : _paths(std::move(paths)), _prefix(std::move(prefix))
            {
                if (_paths.empty() || _prefix.empty() || _prefix.find_first_of("/\\:") != std::string::npos ||
                    _prefix.find('\0') != std::string::npos)
                {
                    throw std::invalid_argument("Supply directories and a file name prefix.");
                }
                for (auto& path : _paths)
                {
                    path = std::filesystem::absolute(path);
                    std::filesystem::create_directories(path);
                }
            }

            std::filesystem::path operator()(std::size_t index) const
            {
                auto name = std::to_string(index);
                if (name.size() < 8)
                {
                    name.insert(0, 8 - name.size(), '0');
                }
                return _paths[index % _paths.size()] / (_prefix + "_segment_" + name + ".dat");
            }

        private:
            std::vector<std::filesystem::path> _paths;
            std::string _prefix;
        };

        static SegmentFactory MakeFactory(FilePaths files)
        {
            return [files = std::move(files)](std::size_t index)
            {
                const auto path = files(index);
                if (std::filesystem::exists(path) && std::filesystem::file_size(path) != 0)
                {
                    throw std::runtime_error("The segment file already holds data. Reopen the array with its recorded length.");
                }
                return std::make_unique<Segment>(path.string());
            };
        }
    };
}
