#!/usr/bin/env bash
# Builds reproduce.cpp under ASan/UBSan against the header from a git revision
# with the destructor bug (default: cpp_0.2.5) and against the working tree.
# Exits 0 only when the old header reports the mismatch and the fix exits cleanly.
# Usage: experiments/heap-destructor-asan/run.sh [before-revision]
set -uo pipefail
here=$(cd "$(dirname "$0")" && pwd)
repo=$(git -C "$here" rev-parse --show-toplevel)
before=${1:-cpp_0.2.5}
cxx=${CXX:-clang++}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/src-before"
git -C "$repo" archive "$before" cpp/Platform.Memory | tar -x -C "$work/src-before"
export ASAN_OPTIONS=alloc_dealloc_mismatch=1:detect_leaks=1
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
  grep -m2 -E 'ERROR: AddressSanitizer|#1 ' "$work/$variant.log"
done
grep -q "alloc-dealloc-mismatch" "$work/before.log" && [[ $before_status -ne 0 && $after_status -eq 0 ]]
