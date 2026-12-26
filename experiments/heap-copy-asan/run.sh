#!/usr/bin/env bash
# Builds reproduce.cpp under ASan/UBSan against the header from a git revision
# with the copy bug (default: upstream main before #121 was fixed, cpp_0.3.1)
# and against the working tree, in both copy-construction and copy-assignment
# modes. Exits 0 only when every old run fails and every fixed run passes.
# Usage: experiments/heap-copy-asan/run.sh [before-revision]
set -uo pipefail
here=$(cd "$(dirname "$0")" && pwd)
repo=$(git -C "$here" rev-parse --show-toplevel)
before=${1:-cpp_0.3.1}
cxx=${CXX:-g++}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/src-before"
git -C "$repo" archive "$before" cpp/Platform.Memory | tar -x -C "$work/src-before"
export ASAN_OPTIONS=detect_leaks=1
export UBSAN_OPTIONS=halt_on_error=1:print_stacktrace=1
result=0
for variant in before after; do
  if [[ $variant == before ]]; then include="$work/src-before/cpp/Platform.Memory"; else include="$repo/cpp/Platform.Memory"; fi
  "$cxx" -std=c++23 -fsanitize=address,undefined -fno-omit-frame-pointer -O0 -g \
    -I "$include" "$here/reproduce.cpp" -o "$work/$variant.bin" > "$work/$variant.build.log" 2>&1 \
    || { cat "$work/$variant.build.log"; exit 2; }
  for mode in copy assign; do
    if [[ $mode == copy ]]; then "$work/$variant.bin" > "$work/$variant-$mode.log" 2>&1; else "$work/$variant.bin" assign > "$work/$variant-$mode.log" 2>&1; fi
    status=$?
    echo "$variant/$mode: exit $status"
    grep -m2 -E 'runtime error|ERROR: AddressSanitizer|FAIL|PASS' "$work/$variant-$mode.log"
    if [[ $variant == before && $status -eq 0 ]] || [[ $variant == after && $status -ne 0 ]]; then result=1; fi
  done
done
exit $result
