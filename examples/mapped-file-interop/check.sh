#!/usr/bin/env bash
set -euo pipefail

if [[ $# != 3 ]]; then
    echo "Usage: $0 CSHARP_FIXTURE CPP_FIXTURE RUST_FIXTURE" >&2
    exit 2
fi

fixtures=$(mktemp -d)
trap 'rm -rf "$fixtures"' EXIT
languages=(csharp cpp rust)
executables=("$@")

"$2" check-reservation "$fixtures"
echo "C++ initial reservation checks passed"

mkdir "$fixtures/cpp-resize"
"$2" verify-resize "$fixtures/cpp-resize"

for writer in "${!languages[@]}"; do
    origin="$fixtures/${languages[writer]}"
    mkdir "$origin"
    "${executables[writer]}" write "$origin"
    for reader in "${!languages[@]}"; do
        # Give each reader a fresh copy of the writer's bytes.
        copy="$fixtures/${languages[writer]}-to-${languages[reader]}"
        cp -R "$origin" "$copy"
        "${executables[reader]}" read "$copy"
        diff -qr "$origin" "$copy"
        echo "${languages[writer]} -> ${languages[reader]} passed"
    done
done
