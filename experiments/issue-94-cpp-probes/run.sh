#!/bin/sh
# Compiles single Platform.Memory C++ headers with stubs and runs them under ASan/UBSan.
set -u
here=$(cd "$(dirname "$0")" && pwd)
SRC="$here/../../cpp/Platform.Memory"
g++ -std=c++20 -g -O0 -fsanitize=address,undefined -fno-sanitize-recover=undefined -include "$here/stubs.h" \
    -I"$SRC" "$here/probes.cpp" -o /tmp/issue94-cpp-probes -ltbb 2>/dev/null \
 || g++ -std=c++20 -g -O0 -fsanitize=address,undefined -fno-sanitize-recover=undefined -include "$here/stubs.h" \
    -I"$SRC" "$here/probes.cpp" -o /tmp/issue94-cpp-probes || exit 1
for p in copy shrink fileArray; do
  echo "== probe: $p"
  ASAN_OPTIONS=detect_leaks=0:alloc_dealloc_mismatch=${MISMATCH:-1} /tmp/issue94-cpp-probes $p > /tmp/issue94-cpp-probe-$p.log 2>&1
  status=$?
  grep -E 'ERROR: AddressSanitizer|runtime error|SUMMARY|=|copying|shrinking|survived' /tmp/issue94-cpp-probe-$p.log | head -6
  echo "exit status: $status"
done
echo "== again with ASAN alloc_dealloc_mismatch=0 to get past #92 and reach the next bug"
for p in copy shrink; do
  echo "== probe: $p"
  ASAN_OPTIONS=detect_leaks=0:alloc_dealloc_mismatch=0 /tmp/issue94-cpp-probes $p > /tmp/issue94-cpp-probe-$p.log 2>&1
  status=$?
  grep -E 'ERROR: AddressSanitizer|runtime error|SUMMARY|=|copying|shrinking|survived|#[0-9] .*(Heap|ZeroBlock|copy)' /tmp/issue94-cpp-probe-$p.log | head -8
  echo "exit status: $status"
done
