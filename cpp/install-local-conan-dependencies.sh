#!/bin/bash
set -e

# CMake 4 removed compatibility with cmake_minimum_required(VERSION < 3.5),
# which is still used by some dependencies (for example cpuinfo and gtest).
export CMAKE_POLICY_VERSION_MINIMUM=3.5

script_dir="$(cd "$(dirname "$0")" && pwd)"

if [ "$#" -gt 0 ]; then
    index_dir="$1"
    shift
else
    index_dir=conan-center-index
    git clone --depth 1 https://github.com/linksplatform/conan-center-index
fi
cd "$index_dir/recipes"
conan create platform.interfaces/all --version 0.3.41 --build=missing
conan create platform.delegates/all --version 0.3.7 --build=missing
conan create platform.exceptions/all --version 0.3.2 --build=missing
conan create platform.converters/all --version 0.2.0 --build=missing
conan create platform.hashing/all --version 0.5.6 --build=missing
conan create platform.ranges/all --version 0.2.0 --build=missing
conan create platform.random/all --version 0.2.0 --build=missing
conan create platform.equality/all --version 0.0.1 --build=missing
# The upstream test_package of platform.collections does not get the ms-gsl
# include path ("gsl/gsl: No such file or directory"), so skip it.
conan create platform.collections/all --version 0.2.1 --build=missing -tf ""

# Build the remaining requirements of conanfile.txt now, while
# CMAKE_POLICY_VERSION_MINIMUM is set, so later installs find them in the cache.
cd "$script_dir"
conan install . --build=missing "$@"
