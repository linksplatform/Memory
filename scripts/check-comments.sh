#!/usr/bin/env bash
# Fails when the code base contains TODO/FIXME/HACK markers or commented-out
# C++/C# code. Such comments must be converted to GitHub issues instead
# (see https://github.com/linksplatform/Memory/issues/15).
set -euo pipefail
cd "$(dirname "$0")/.."
status=0
reject_matches() {
    local result
    if git grep -n -I -E "${@:3}" -e "$1" -- cpp csharp; then
        echo "error: $2" >&2
        status=1
    else
        result=$?
        if (( result != 1 )); then exit "$result"; fi
    fi
}

reject_matches '\b(TODO|FIXME|HACK|XXX)\b' 'TODO-like markers found; convert them to GitHub issues.' -i

# Match syntax after exactly two slashes. Words like "public" and "return"
# also begin prose. Declaration punctuation distinguishes those cases.
keyword='(public|protected|private|virtual|override|where|get|set|return)\b.*[;:(){}]'
identifier='[A-Za-z_][A-Za-z0-9_:<>]*'
assignment="$identifier\s*=\s*[^=[:space:]]"
reject_matches "^\\s*//\\s*([{}]|$keyword|$assignment|$identifier\s+$assignment.*;)" 'commented-out code found; remove it and track the idea in a GitHub issue.'
exit "$status"
