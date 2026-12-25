#!/usr/bin/env bash
set -euo pipefail

if [[ ! "$ARTIFACT_ID" =~ ^[0-9]+$ || ! "$ARTIFACT_DIGEST" =~ ^[a-f0-9]{64}$ ]]; then
  echo '::error::Expected an artifact ID and SHA-256 digest from upload-artifact.'
  exit 1
fi

directory=$(mktemp -d)
trap 'rm -rf -- "$directory"' EXIT
archive="$directory/artifact.zip"
url="$GITHUB_API_URL/repos/$GITHUB_REPOSITORY/actions/artifacts/$ARTIFACT_ID/zip"

# GitHub can return 404 for the ZIP after the artifact metadata becomes visible.
for delay in 0 1 2 4 8 16; do
  sleep "$delay"
  status=$(curl --silent --show-error --retry 2 --location --proto-redir '=https' \
    --output "$archive" --write-out '%{http_code}' \
    --header "Authorization: Bearer $GH_TOKEN" "$url")
  case "$status" in
    200) break ;;
    404) echo "Uploaded artifact $ARTIFACT_ID is not downloadable yet (HTTP 404)." ;;
    *) echo "::error::Downloading artifact $ARTIFACT_ID returned HTTP $status."; exit 1 ;;
  esac
done

if [[ "$status" != 200 ]]; then
  echo "::error::Uploaded artifact $ARTIFACT_ID did not become downloadable after retries."
  exit 1
fi

printf '%s  %s\n' "$ARTIFACT_DIGEST" "$archive" | sha256sum --check
python3 "$(dirname "$0")/extract.py" "$archive" "$directory/files"
diff -r "$SOURCE" "$directory/files"
echo "Verified the archived files and SHA-256 digest for artifact $ARTIFACT_ID."
