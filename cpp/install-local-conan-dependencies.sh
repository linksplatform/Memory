#!/bin/bash
set -e

# CMake 4 removed compatibility with cmake_minimum_required(VERSION < 3.5),
# which is still used by some dependencies (for example cpuinfo and gtest).
export CMAKE_POLICY_VERSION_MINIMUM=3.5

script_dir="$(cd "$(dirname "$0")" && pwd)"

git clone https://github.com/linksplatform/conan-center-index
cd conan-center-index && cd recipes
# These recipes use the Conan 1 warning API when validating MSVC.
sed -i 's/self\.output\.warn(/self.output.warning(/g' \
    platform.converters/all/conanfile.py platform.hashing/all/conanfile.py
recipe_test_options=()
if [[ ${OS:-} == Windows_NT ]]; then
    # Older upstream test packages fail to generate a CMake toolchain for MSVC.
    recipe_test_options=(-tf "")
fi
conan create platform.interfaces/all --version 0.3.41 --build=missing "${recipe_test_options[@]}"
conan create platform.delegates/all --version 0.3.7 --build=missing "${recipe_test_options[@]}"
conan create platform.exceptions/all --version 0.3.2 --build=missing "${recipe_test_options[@]}"
conan create platform.converters/all --version 0.2.0 --build=missing "${recipe_test_options[@]}"
conan create platform.hashing/all --version 0.5.6 --build=missing "${recipe_test_options[@]}"
conan create platform.ranges/all --version 0.2.0 --build=missing "${recipe_test_options[@]}"
conan create platform.random/all --version 0.2.0 --build=missing "${recipe_test_options[@]}"
conan create platform.equality/all --version 0.0.1 --build=missing "${recipe_test_options[@]}"
# The upstream test_package of platform.collections does not get the ms-gsl
# include path ("gsl/gsl: No such file or directory"), so skip it.
conan create platform.collections/all --version 0.2.1 --build=missing -tf ""

# Build the remaining requirements of conanfile.txt now, while
# CMAKE_POLICY_VERSION_MINIMUM is set, so later installs find them in the cache.
cd "$script_dir"
conan install . --build=missing
