#!/usr/bin/env bash
# Fails when the code base contains TODO/FIXME/HACK markers or commented-out
# C++/C# code. Such comments must be converted to GitHub issues instead
# (see https://github.com/linksplatform/Memory/issues/15).
set -euo pipefail
cd "$(dirname "$0")/.."
status=0
if git grep -n -I -i -E '\b(TODO|FIXME|HACK|XXX)\b' -- cpp csharp; then
    echo "error: TODO-like markers found; convert them to GitHub issues." >&2
    status=1
fi
# A commented-out line looks like code: '//' (but not '///') followed by a
# C++/C# keyword, an access specifier or a lone brace.
if git grep -n -I -E '^\s*//[^/].*' -- cpp csharp \
    | grep -E '//\s*(\{|\}|(public|protected|private|virtual|override|where|get|set|return)\b|[A-Za-z_][A-Za-z0-9_:<>]*\s*=\s*[^=])'; then
    echo "error: commented-out code found; remove it and track the idea in a GitHub issue." >&2
    status=1
fi
exit $status
