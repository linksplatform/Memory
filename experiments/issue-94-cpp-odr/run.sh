#!/bin/sh
# Links two translation units that both include Platform.Memory's memory_mapped_file sources, as Platform.Memory.h does.
set -u
SRC=../../cpp/Platform.Memory
g++ -std=c++20 -I"$SRC" a.cpp b.cpp -o /tmp/odr-probe 2>&1 | grep -E 'multiple definition|error' | head -5
echo "exit status of link: $(g++ -std=c++20 -I"$SRC" a.cpp b.cpp -o /tmp/odr-probe >/dev/null 2>&1; echo $?)"
