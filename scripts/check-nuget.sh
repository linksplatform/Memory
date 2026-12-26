#!/usr/bin/env bash
# Adapted from the C# template's nuget-auth.mjs (33dced9, Unlicense).
# Only run on trusted main. NuGet checks authentication and the push scope
# here, deferring package-specific authorization to publication.
set -euo pipefail

case "$1" in
    csharp) package=Platform.Memory ;;
    cpp) package=Platform.Memory.TemplateLibrary ;;
    *) exit 2 ;;
esac
if [[ -z "${NUGET_TOKEN:-}" ]]; then
    echo "::error::Set NUGET_TOKEN for $package or configure NuGet Trusted Publishing with NUGET_USER."
    exit 1
fi

response=$(mktemp)
trap 'rm -f "$response"' EXIT
# Keep the token out of argv and never follow a redirect with the API key.
if ! status=$(printf 'X-NuGet-ApiKey: %s\n' "$NUGET_TOKEN" |
    curl -q --silent --show-error --max-time 20 --header @- --data '' \
        --output "$response" --write-out '%{http_code}' \
        "https://www.nuget.org/api/v2/package/create-verification-key/$package"); then
    status=unknown
fi
case "$status" in
    200)
        if jq -e '.Key | type == "string" and length > 0' "$response" >/dev/null 2>&1; then
            echo "NuGet authenticated the key. Publication will check access to $package."
            exit 0
        fi
        ;;
    401|403)
        echo "::error::NuGet rejected NUGET_TOKEN (HTTP $status). Renew it with push scope for $package or configure NUGET_USER."
        exit 1
        ;;
esac
echo "::error::NuGet authentication status unknown (HTTP $status). Check registry availability and retry the saved release."
exit 1
