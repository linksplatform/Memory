#!/bin/bash
set -e

# CMake 4 removed compatibility with cmake_minimum_required(VERSION < 3.5),
# which is still used by some dependencies (for example cpuinfo and gtest).
export CMAKE_POLICY_VERSION_MINIMUM=3.5

script_dir="$(cd "$(dirname "$0")" && pwd)"

cd "$script_dir"
conan install . --build=missing
