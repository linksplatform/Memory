#!/usr/bin/env bash
set -euo pipefail

detector=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)/scripts/check-csharp-changes.sh
fixture=$(mktemp -d)
trap 'rm -rf "$fixture"' EXIT
export GITHUB_OUTPUT="$fixture/output"

assert_changed() {
    local name=$1 expected=$2 before=$3 after=$4 actual
    : > "$GITHUB_OUTPUT"
    bash "$detector" "$before" "$after"
    actual=$(cat "$GITHUB_OUTPUT")
    if [[ $actual != "isCsFilesChanged=$expected" ]]; then
        printf 'FAIL (%s): expected %s, got %s\n' "$name" "$expected" "$actual" >&2
        exit 1
    fi
}

commit() {
    git add -A
    git commit -qm "$1"
    git rev-parse HEAD
}

git init -q --initial-branch=main "$fixture/source"
cd "$fixture/source"
git config user.name "Change detection test"
git config user.email "fixture@example.invalid"
mkdir -p 'csharp/sub dir'
source_file=$'csharp/sub dir/Example\nfile.cs'
printf 'initial\n' > README.md
initial=$(commit initial)

printf 'class Example {}\n' > "$source_file"
source_added=$(commit 'add C# source')
printf 'documentation\n' >> README.md
docs_changed=$(commit 'edit README')

assert_changed 'C# edit in an earlier commit of the push' true "$initial" "$docs_changed"
assert_changed 'documentation only' false "$source_added" "$docs_changed"
assert_changed 'created ref with C# files' true 0000000000000000000000000000000000000000 "$docs_changed"
assert_changed 'created ref without C# files' false 0000000000000000000000000000000000000000 "$initial"

git mv "$source_file" "${source_file%.cs}.txt"
renamed=$(commit 'rename out of C#')
assert_changed 'rename out of C#' true "$docs_changed" "$renamed"
git mv "${source_file%.cs}.txt" "$source_file"
restored=$(commit 'rename back into C#')
assert_changed 'rename into C#' true "$renamed" "$restored"
assert_changed 'no net C# changes in a push' false "$docs_changed" "$restored"

git rm -q -- "$source_file"
deleted=$(commit 'delete C# source')
assert_changed 'deletion' true "$restored" "$deleted"

git switch -q -c rewritten "$initial"
printf 'rewritten\n' >> README.md
rewritten=$(commit 'rewrite main without C# source')
git branch -f main "$rewritten"
git clone -q --depth=1 --branch main "file://$fixture/source" "$fixture/checkout"
cd "$fixture/checkout"
assert_changed 'force-push from an unavailable former tip' true "$restored" "$rewritten"

: > "$GITHUB_OUTPUT"
if bash "$detector" "$rewritten" 1111111111111111111111111111111111111111 2> "$fixture/git-error"; then
    printf 'FAIL: diff accepted an invalid commit\n' >&2
    exit 1
fi
if [[ -s $GITHUB_OUTPUT ]]; then
    printf 'FAIL: diff failure emitted a successful change result\n' >&2
    exit 1
fi

printf 'C# source change detection checks passed.\n'
