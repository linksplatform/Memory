#!/usr/bin/env bash
set -euo pipefail

upstream=linksplatform/mem-rs
tag=$(gh api "repos/$upstream/releases/latest" --jq .tag_name)
if [[ ! "$tag" =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    printf 'Expected a stable mem-rs release tag, got %s\n' "$tag" >&2
    exit 1
fi

release=$(gh api "repos/$upstream/commits/$tag" --jq .sha)
if [[ ! "$release" =~ ^[0-9a-f]{40}$ ]]; then
    printf 'Could not resolve %s to a commit\n' "$tag" >&2
    exit 1
fi

current=$(git rev-parse HEAD:rust)
if [[ "$release" == "$current" ]]; then
    printf 'The Rust submodule already points to %s (%s).\n' "$tag" "$release"
    exit 0
fi

status=$(gh api "repos/$upstream/compare/$current...$release" --jq .status)
case "$status" in
    behind)
        printf 'Skipping %s (%s) because it predates the Rust pin %s.\n' "$tag" "$release" "$current"
        ;;
    ahead|diverged)
        printf 'tag=%s\ncommit=%s\n' "$tag" "$release" >> "$GITHUB_OUTPUT"
        ;;
    *)
        printf 'Unexpected comparison result for %s: %s\n' "$tag" "$status" >&2
        exit 1
        ;;
esac
