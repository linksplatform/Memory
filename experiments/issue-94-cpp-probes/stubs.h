// Minimal stand-ins for Platform.Ranges / Platform.Exceptions so that individual Platform.Memory
// headers can be compiled without conan. Only the API surface the headers use is provided.
#pragma once
#include <algorithm>
#include <cstddef>
#include <cstdlib>
#include <execution>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <limits>
#include <ranges>
#include <stdexcept>
#include <unistd.h>
namespace Platform::Ranges {
    struct Range { std::size_t Minimum, Maximum; Range(std::size_t a, std::size_t b) : Minimum(a), Maximum(b) {} };
    namespace Ensure::Always {
        inline void ArgumentInRange(std::size_t v, Range r) {
            if (v < r.Minimum || v > r.Maximum) throw std::out_of_range("ArgumentInRange");
        }
    }
}
namespace Platform::Exceptions {}
