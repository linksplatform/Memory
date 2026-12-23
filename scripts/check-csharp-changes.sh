#!/usr/bin/env bash
set -euo pipefail

before=$1
after=$2

if [[ $before == 0000000000000000000000000000000000000000 ]]; then
    # A new ref has no previous commit.
    before=$(git hash-object -t tree /dev/null)
elif ! git cat-file -e "${before}^{commit}" 2>/dev/null; then
    # A force-push can leave the previous tip outside the fetched history.
    git fetch --no-tags origin "$before"
fi

changed=false
git diff --quiet "$before" "$after" -- '*.cs' || {
    status=$?
    if [[ $status != 1 ]]; then
        exit "$status"
    fi
    changed=true
}

printf 'isCsFilesChanged=%s\n' "$changed" >> "$GITHUB_OUTPUT"
