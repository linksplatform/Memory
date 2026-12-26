#!/usr/bin/env bash
set -euo pipefail

if [ "$#" -ne 4 ]; then
    echo "Usage: $0 <googletest-source> <gsl-include> <mio-include> <output-directory>" >&2
    exit 2
fi

repo_dir="$(cd "$(dirname "$0")/../.." && pwd)"
mkdir -p "$4"
"${CXX:-g++}" -std=c++23 -O0 -g1 -Wall -Wextra -Wno-deprecated-declarations \
    -fsanitize=address,undefined -fno-omit-frame-pointer \
    -I "$repo_dir/cpp/Platform.Memory" -I "$1/googletest/include" \
    -I "$1/googletest" -I "$2" -I "$3" \
    "$repo_dir/cpp/Platform.Memory.Tests/TranslationParityTests.cpp" \
    "$1/googletest/src/gtest-all.cc" "$1/googletest/src/gtest_main.cc" \
    -pthread -o "$4/translation-parity-tests"

ASAN_OPTIONS=alloc_dealloc_mismatch=1:detect_leaks=1 \
UBSAN_OPTIONS=halt_on_error=1:print_stacktrace=1 \
    "$4/translation-parity-tests"
