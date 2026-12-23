#pragma once

#include <cstddef>
#include <filesystem>
#include <functional>
#include <string_view>

namespace Platform::Memory
{
    enum class FileMappedMemoryLogLevel { Trace, Debug, Warning };
    struct FileMappedMemoryLogEvent
    {
        FileMappedMemoryLogLevel Level;
        std::string_view Operation;
        const std::filesystem::path& Path;
        std::size_t Offset;
        std::size_t Length;
    };
    // Empty by default. Diagnostics cannot change the outcome of an operation.
    using FileMappedMemoryLog = std::function<void(const FileMappedMemoryLogEvent&)>;
}
