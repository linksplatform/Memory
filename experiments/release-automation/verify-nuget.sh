#!/usr/bin/env bash
set -euo pipefail
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
export PATH="$tmp:$PATH"
cat > "$tmp/curl" <<'STUB'
#!/usr/bin/env bash
[[ ${!#} == https://api.nuget.org/v3-flatcontainer/platform.memory/1.2.3/platform.memory.1.2.3.nupkg ]] || exit 1
echo "$CODE" >> "$0.calls"
if [[ $CODE == retry ]]; then
    if [[ $(wc -l < "$0.calls") == 1 ]]; then echo 404; else echo 200; fi
else
    echo "$CODE"
fi
STUB
ln -s /bin/true "$tmp/sleep"
chmod +x "$tmp/curl"
CODE=retry bash scripts/verify-nuget.sh Platform.Memory 1.2.3 > "$tmp/result"
test "$(wc -l < "$tmp/curl.calls")" == 2
for code in 403 429; do
    : > "$tmp/curl.calls"
    if CODE=$code bash scripts/verify-nuget.sh Platform.Memory 1.2.3 > "$tmp/result"; then exit 1; fi
    if [[ $code == 403 ]]; then expected=1; else expected=30; fi
    test "$(wc -l < "$tmp/curl.calls")" == "$expected"
done

# Simulate the credential exchange. Neither credential may appear in output.
cat > "$tmp/curl" <<'STUB'
#!/usr/bin/env bash
set -eu
read -r header
[[ $header == "X-NuGet-ApiKey: $NUGET_TOKEN" ]]
[[ $* != *"$NUGET_TOKEN"* ]]
[[ ${!#} == "https://www.nuget.org/api/v2/package/create-verification-key/$EXPECTED" ]]
while [[ $1 != --output ]]; do shift; done
case "$CODE" in
    network) exit 7 ;;
    malformed) echo '{}' > "$2"; echo 200 ;;
    *) echo '{"Key":"temporary-value"}' > "$2"; echo "$CODE" ;;
esac
STUB
export NUGET_TOKEN=fixture-value
for target in csharp cpp; do
    export EXPECTED=Platform.Memory
    if [[ $target == cpp ]]; then EXPECTED+=.TemplateLibrary; fi
    for code in 200 401 403 429 network malformed; do
        if CODE=$code bash scripts/check-nuget.sh "$target" > "$tmp/result" 2>&1; then
            [[ $code == 200 ]]
        elif [[ $code == 401 || $code == 403 ]]; then
            grep -q 'rejected' "$tmp/result"
        else
            [[ $code != 200 ]]
            grep -q 'unknown' "$tmp/result"
        fi
        if grep -Eq 'fixture-value|temporary-value' "$tmp/result"; then exit 1; fi
    done
done
if NUGET_TOKEN='' bash scripts/check-nuget.sh cpp > "$tmp/result"; then exit 1; fi
grep -q 'Set NUGET_TOKEN' "$tmp/result"
