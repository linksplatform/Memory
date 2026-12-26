#!/usr/bin/env bash
set -euo pipefail

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mkdir "$tmp/scripts" "$tmp/cpp"
cp scripts/check-comments.sh "$tmp/scripts"
cd "$tmp"
git init -q -b main
touch cpp/test.cpp
git add cpp/test.cpp
check() {
    local status=0
    echo "$2" > cpp/test.cpp
    bash scripts/check-comments.sh > output 2>&1 || status=$?
    if [[ $status != "$1" ]]; then
        echo "Expected $1 for $2, got $status"
        cat output
        exit 1
    fi
}
check 0 '// public API documentation'
check 0 '// With TMemory = IDirectMemory the adapter wraps a memory object.'
check 0 '/// public int Example();'
check 0 '// equality == comparison'
check 1 '// public:'
check 1 '// private int example;'
check 1 '// int value = 42;'
check 1 '// return value;'
check 1 '// TODO remove'
check 1 '// fixme remove'
mv .git repo
if bash scripts/check-comments.sh > output 2>&1; then
    echo 'Expected a repository error'
    exit 1
fi
