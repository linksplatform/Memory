#!/usr/bin/env bash
set -euo pipefail

script_dir="$(cd "$(dirname "$0")" && pwd)"
conan install "$script_dir" --build=missing -s:h compiler.cppstd=23 -c tools.cmake.cmaketoolchain:user_presets= "$@"
