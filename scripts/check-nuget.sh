#!/usr/bin/env bash
# Based on the C++ template's preflight-credentials.sh (49e80f4, Unlicense).
# These packages already exist. Verify the original key against a known public
# version so NuGet evaluates the owner's package glob without creating a key.
set -euo pipefail

case "$1" in
    csharp) package=Platform.Memory; version=0.4.1 ;;
    cpp) package=Platform.Memory.TemplateLibrary; version=0.1.0 ;;
    *) exit 2 ;;
esac
if [[ -z "${NUGET_TOKEN:-}" ]]; then
    echo "::error::Set NUGET_TOKEN for $package or configure NuGet Trusted Publishing with NUGET_USER."
    exit 1
fi

response=$(mktemp)
trap 'rm -f "$response"' EXIT
for attempt in 1 2 3; do
    # Never put the token in argv, follow redirects, or print the response.
    if ! status=$(printf 'X-NuGet-ApiKey: %s\n' "$NUGET_TOKEN" |
        curl -q --silent --show-error --max-time 20 --header @- \
            --output "$response" --write-out '%{http_code}' \
            "https://www.nuget.org/api/v2/verifykey/$package/$version"); then
        status=unknown
    fi
    if [[ ${CI_VERBOSE:-} == true ]]; then
        echo "NuGet scope check for $package $version, attempt $attempt/3, HTTP $status."
    fi
    case "$status" in
        200)
            # VerifyPackageKey returns an empty result. A login page is not proof.
            [[ ! -s "$response" ]] || break
            echo "NuGet verified push scope for $package against $version."
            exit 0 ;;
        401|403)
            echo "::error::NuGet rejected access to $package (HTTP $status). Configure NUGET_USER and Trusted Publishing for this workflow or renew NUGET_TOKEN with push scope for this owner and package. Retry on main."
            exit 1 ;;
        429|5??|unknown) if (( attempt < 3 )); then sleep "$((attempt * 2))"; fi ;;
        *) break ;;
    esac
done
echo "::error::NuGet push scope unknown for $package $version (HTTP $status). Check the public version and registry availability before retrying on main."
exit 1
