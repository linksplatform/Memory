#!/usr/bin/env bash
set -euo pipefail
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
export PATH="$tmp:$PATH"
python3 - "$tmp" <<'PYTHON'
from pathlib import Path
from runpy import run_path
from sys import argv
from unittest.mock import patch
from zipfile import ZipFile

for name, package, version in (("good", "Platform.Memory", "1.2.3"), ("wrong", "Other", "1.2.3"),
                               ("stale", "Platform.Memory", "1.2.2")):
    with ZipFile(Path(argv[1]) / name, "w") as archive:
        archive.writestr(f"{package}.nuspec", f'<package xmlns="urn:nuget"><metadata><id>{package}</id>'
                        f'<version>{version}</version></metadata></package>')
for name, declaration, identity in (
    ("entity", '<!DOCTYPE package [<!ENTITY id "Platform.Memory">]>', "&id;"),
    ("duplicate", "", "Platform.Memory</id><id>Other"),
):
    with ZipFile(Path(argv[1]) / name, "w") as archive:
        archive.writestr("test.nuspec", f'{declaration}<package><metadata><id>{identity}</id>'
                         '<version>1.2.3</version></metadata></package>')
# Use a tiny valid package and simulate the registry size boundary.
check = run_path("scripts/check-nupkg.py")["check"]
with patch.object(Path, "stat") as stat:
    stat.return_value.st_size = 250_000_001
    try:
        check(Path(argv[1]) / "good", "Platform.Memory", "1.2.3")
    except ValueError as error:
        assert "250 MB" in str(error)
    else:
        raise AssertionError("Accepted an oversized package")
PYTHON
echo 'not a package' > "$tmp/invalid"
cat > "$tmp/curl" <<'STUB'
#!/usr/bin/env bash
[[ ${!#} == https://api.nuget.org/v3-flatcontainer/platform.memory/1.2.3/platform.memory.1.2.3.nupkg ]] || exit 1
echo "$CODE" >> "$0.calls"
while [[ $1 != --output ]]; do shift; done
cat "$(dirname "$0")/${PACKAGE:-good}" > "$2"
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
for package in invalid stale wrong entity duplicate; do
    if PACKAGE=$package CODE=200 bash scripts/verify-nuget.sh Platform.Memory 1.2.3 > "$tmp/result" 2>&1; then
        echo "Accepted package fixture $package"
        exit 1
    fi
done
for code in 403 429; do
    : > "$tmp/curl.calls"
    if CODE=$code bash scripts/verify-nuget.sh Platform.Memory 1.2.3 > "$tmp/result"; then exit 1; fi
    if [[ $code == 403 ]]; then expected=1; else expected=30; fi
    test "$(wc -l < "$tmp/curl.calls")" == "$expected"
done

# The static key preflight must fail closed on unknown responses, including HTTP 400.
cat > "$tmp/curl" <<'STUB'
#!/usr/bin/env bash
set -eu
read -r header
[[ $header == "X-NuGet-ApiKey: $NUGET_TOKEN" ]]
[[ $* != *"$NUGET_TOKEN"* && $* != *--location* && $* != *-L* ]]
[[ ${!#} == "https://www.nuget.org/api/v2/verifykey/$EXPECTED" ]]
echo "$CODE" >> "$0.calls"
while [[ $1 != --output ]]; do shift; done
case "$CODE" in
    network) exit 7 ;;
    400) echo 'temporary-value' > "$2"; echo 400 ;;
    malformed) echo 'temporary-value' > "$2"; echo 200 ;;
    transient) if [[ $(wc -l < "$0.calls") == 1 ]]; then echo 503; else echo 200; fi ;;
    *) echo "$CODE" ;;
esac
STUB
export NUGET_TOKEN=fixture-value CI_VERBOSE=true
for target in csharp cpp; do
    export EXPECTED=Platform.Memory/0.4.1
    if [[ $target == cpp ]]; then EXPECTED=Platform.Memory.TemplateLibrary/0.1.0; fi
    for code in 200 302 400 401 403 404 429 500 network malformed transient; do
        : > "$tmp/curl.calls"
        if CODE=$code bash scripts/check-nuget.sh "$target" > "$tmp/result" 2>&1; then
            [[ $code == 200 || $code == transient ]]
            grep -q 'verified push scope' "$tmp/result"
        elif [[ $code == 401 || $code == 403 ]]; then
            grep -q 'rejected' "$tmp/result"
        else
            [[ $code != 200 && $code != transient ]]
            grep -q 'push scope unknown' "$tmp/result"
        fi
        case "$code" in
            transient) expected=2 ;;
            network|429|500) expected=3 ;;
            *) expected=1 ;;
        esac
        test "$(wc -l < "$tmp/curl.calls")" == "$expected"
        if grep -Eq 'fixture-value|temporary-value' "$tmp/result"; then exit 1; fi
    done
done
if NUGET_TOKEN='' bash scripts/check-nuget.sh cpp > "$tmp/result"; then exit 1; fi
grep -q 'Set NUGET_TOKEN' "$tmp/result"
