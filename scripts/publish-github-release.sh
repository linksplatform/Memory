#!/usr/bin/env bash
set -euo pipefail

target=$1
version=$2
release_ref=$3
shift 3

case "$target" in
  csharp) title="[C#] $version"; package=Platform.Memory ;;
  cpp) title="[C++] $version"; package=Platform.Memory.TemplateLibrary ;;
  *) exit 2 ;;
esac

tag="${target}_$version"
notes="$RUNNER_TEMP/$target-release-notes.md"
printf 'https://www.nuget.org/packages/%s/%s\n\n' "$package" "$version" > "$notes"
python3 scripts/release.py notes "$target" >> "$notes"

# An existing tag takes precedence over --target. Verify it before reusing it.
tags=$(git ls-remote origin "refs/tags/$tag" "refs/tags/$tag^{}")
if [[ -n "$tags" ]]; then
  tagged_ref=$(awk 'NR == 1 {first = $1} /\^\{\}$/ {peeled = $1} END {print peeled ? peeled : first}' <<< "$tags")
  if [[ "$tagged_ref" != "$release_ref" ]]; then
    echo "::error::$tag already points to $tagged_ref instead of $release_ref."
    exit 1
  fi
fi

if receipt=$(gh release view "$tag" --repo "$GITHUB_REPOSITORY" --json isDraft,targetCommitish,tagName \
  2>"$RUNNER_TEMP/release-lookup.log"); then
  if ! state=$(jq -er --arg tag "$tag" '
    select(.tagName == $tag and (.isDraft | type) == "boolean" and
           (.targetCommitish | type) == "string" and .targetCommitish != "") |
    [.isDraft, .targetCommitish] | @tsv' <<< "$receipt"); then
    echo "::error::Invalid release data for $tag. Check the GitHub release before retrying."
    exit 1
  fi
  IFS=$'\t' read -r draft draft_ref <<< "$state"
  if [[ "$draft" == false ]]; then
    exit 0
  fi
  if [[ "$draft_ref" != "$release_ref" ]]; then
    echo "::error::The $tag draft targets $draft_ref instead of $release_ref."
    exit 1
  fi
  if (( $# )); then
    gh release upload "$tag" --repo "$GITHUB_REPOSITORY" --clobber "$@"
  fi
  gh release edit "$tag" --repo "$GITHUB_REPOSITORY" --draft=false --title "$title" --notes-file "$notes"
else
  if [[ $(cat "$RUNNER_TEMP/release-lookup.log") != 'release not found' ]]; then
    cat "$RUNNER_TEMP/release-lookup.log" >&2
    echo "::error::Cannot determine the status of $tag. Check GitHub access before retrying."
    exit 1
  fi
  gh release create "$tag" --repo "$GITHUB_REPOSITORY" --target "$release_ref" \
    --title "$title" --notes-file "$notes" "$@"
fi
