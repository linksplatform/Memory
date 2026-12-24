#!/usr/bin/env bash
# Builds reproduce.cpp under ASan/UBSan against the header from a git revision
# with the shrink bug (default: cpp_0.3.1) and against the working tree, with a
# 64 MiB per-allocation limit so the old underflowing memset cannot run away.
# Exits 0 only when the old header fails and the fix passes.
# Usage: experiments/heap-resize-asan/run.sh [before-revision]
set -uo pipefail
here=$(cd "$(dirname "$0")" && pwd)
repo=$(git -C "$here" rev-parse --show-toplevel)
before=${1:-cpp_0.3.1}
cxx=${CXX:-clang++}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/src-before"
git -C "$repo" archive "$before" cpp/Platform.Memory | tar -x -C "$work/src-before"
export ASAN_OPTIONS=allocator_may_return_null=1:max_allocation_size_mb=64:alloc_dealloc_mismatch=1:detect_leaks=1
export UBSAN_OPTIONS=halt_on_error=1:print_stacktrace=1
for variant in before after; do
  if [[ $variant == before ]]; then include="$work/src-before/cpp/Platform.Memory"; else include="$repo/cpp/Platform.Memory"; fi
  "$cxx" -std=c++20 -fsanitize=address,undefined -fno-omit-frame-pointer -O0 -g \
    -I "$include" "$here/reproduce.cpp" -o "$work/$variant.bin" > "$work/$variant.build.log" 2>&1 \
    || { cat "$work/$variant.build.log"; exit 2; }
  "$work/$variant.bin" > "$work/$variant.log" 2>&1
  status=$?
  echo "$variant: exit $status"
  if [[ $variant == before ]]; then before_status=$status; else after_status=$status; fi
  grep -m3 -E 'ERROR: AddressSanitizer|FAIL|PASS' "$work/$variant.log"
done
[[ $before_status -ne 0 && $after_status -eq 0 ]]
