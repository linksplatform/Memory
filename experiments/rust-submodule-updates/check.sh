#!/usr/bin/env bash
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
cd "$root"
output=$(mktemp)
trap 'unlink "$output"' EXIT

export GITHUB_OUTPUT="$output"
export CURRENT_PIN
CURRENT_PIN=$(git rev-parse HEAD:rust)
export RELEASE_TAG=v0.8.1 RELEASE_COMMIT COMPARE_STATUS

gh() {
    case "$2 $3 $4" in
        'repos/linksplatform/mem-rs/releases/latest --jq .tag_name')
            printf '%s\n' "$RELEASE_TAG"
            ;;
        "repos/linksplatform/mem-rs/commits/$RELEASE_TAG --jq .sha")
            printf '%s\n' "$RELEASE_COMMIT"
            ;;
        "repos/linksplatform/mem-rs/compare/$CURRENT_PIN...$RELEASE_COMMIT --jq .status")
            printf '%s\n' "$COMPARE_STATUS"
            ;;
        *)
            printf 'Unexpected gh call: %s\n' "$*" >&2
            return 1
            ;;
    esac
}
export -f gh

RELEASE_COMMIT=$CURRENT_PIN COMPARE_STATUS=unexpected bash scripts/check-mem-rs-release.sh
test ! -s "$output"

RELEASE_COMMIT=0123456789abcdef0123456789abcdef01234567
for COMPARE_STATUS in ahead diverged; do
    : > "$output"
    bash scripts/check-mem-rs-release.sh
    diff -u <(printf 'tag=%s\ncommit=%s\n' "$RELEASE_TAG" "$RELEASE_COMMIT") "$output"
done

: > "$output"
COMPARE_STATUS=behind bash scripts/check-mem-rs-release.sh
test ! -s "$output"

if RELEASE_TAG=v0.8.1-rc.1 bash scripts/check-mem-rs-release.sh; then
    printf 'The checker accepted a prerelease tag.\n' >&2
    exit 1
fi
test ! -s "$output"

printf 'Release selection tests passed.\n'
