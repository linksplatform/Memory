#!/usr/bin/env bash
# Verify public availability independently of the authenticated publish job.
set -euo pipefail

package=${1,,}
version=$2
[[ $package =~ ^[a-z0-9.]+$ && $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]
url="https://api.nuget.org/v3-flatcontainer/$package/$version/$package.$version.nupkg"
archive=$(mktemp)
trap 'rm -f "$archive"' EXIT
for attempt in {1..30}; do
    if ! code=$(curl -q -sS --max-time 30 --output "$archive" --write-out '%{http_code}' "$url"); then
        code=unknown
    fi
    case "$code" in
        200)
            python3 "$(dirname "$0")/check-nupkg.py" "$archive" "$package" "$version"
            echo "$package $version is publicly downloadable after ${SECONDS}s."
            exit 0 ;;
        404|429|5??|unknown) echo "Public package lookup returned $code after ${SECONDS}s (attempt $attempt)." ;;
        *) echo "::error::NuGet returned HTTP $code for $url. Check public package access."; exit 1 ;;
    esac
    if (( attempt < 30 )); then sleep 30; fi
done
echo "::error::Public availability remains unknown for $url. Check NuGet indexing before retrying."
exit 1
