#!/usr/bin/env bash
set -euo pipefail
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
export PATH="$tmp:$PATH" RUN_ID=42 GITHUB_REPOSITORY=test/Memory ATTEMPT=1
cat > "$tmp/gh" <<'STUB'
#!/usr/bin/env bash
case "$*" in
    *'/jobs?'*) echo "$JOBS" ;;
    *'/annotations?'*) echo "$MESSAGE" ;;
    'run rerun 42 --failed --repo test/Memory') touch "$0.called" ;;
    *) exit 2 ;;
esac
STUB
chmod +x "$tmp/gh"
export MESSAGE='was not acquired by Runner'
export JOBS='{"jobs":[{"id":123,"steps":[],"conclusion":"cancelled"}]}'
bash scripts/check-runner.sh
test -e "$tmp/gh.called"
rm "$tmp/gh.called"
MESSAGE='Cancelled by the user' bash scripts/check-runner.sh
JOBS='{"jobs":[{"id":123,"steps":[{}],"conclusion":"failure"}]}' bash scripts/check-runner.sh
if ATTEMPT=3 bash scripts/check-runner.sh > "$tmp/exhausted"; then exit 1; fi
test ! -e "$tmp/gh.called"
