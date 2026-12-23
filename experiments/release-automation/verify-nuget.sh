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
