#!/usr/bin/env bash
# Fail when a workflow restricts which pull request activity runs it.
#
# A `pull_request` trigger with `types:` replaces GitHub's default activity
# types (opened, synchronize, reopened). `types: [edited]` once made the C++
# tests run only when a pull request description changed (issue #116), so
# pull request triggers must keep the default activity types.
#
# Usage: check-workflow-triggers.sh [workflow-file...]
# Without arguments, checks every workflow in .github/workflows.
set -euo pipefail

if (($# == 0)); then
    root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
    shopt -s nullglob
    set -- "$root"/.github/workflows/*.yml "$root"/.github/workflows/*.yaml
fi

status=0
for workflow in "$@"; do
    awk -v file="$workflow" '
        function indentation(text) {
            match(text, /^ */)
            return RLENGTH
        }
        function report(message) {
            printf "%s:%d: %s\n", file, NR, message
            failed = 1
        }
        /^[[:space:]]*(#.*)?$/ { next }
        {
            depth = indentation($0)
            line = substr($0, depth + 1)
            sub(/[[:space:]]+#.*$/, "", line)
        }
        depth == 0 {
            in_on = line ~ /^("on"|\047on\047|on):/
            in_pull_request = 0
            if (in_on && line ~ /types/) {
                report("inline pull_request trigger restricts activity types")
            }
            next
        }
        !in_on { next }
        in_pull_request && depth <= pull_request_depth { in_pull_request = 0 }
        !in_pull_request && line ~ /^pull_request:/ {
            in_pull_request = 1
            pull_request_depth = depth
            child_depth = 0
            if (line ~ /types/) {
                report("pull_request trigger restricts activity types")
            }
            next
        }
        in_pull_request {
            if (!child_depth) child_depth = depth
            if (depth == child_depth && line ~ /^types:/) {
                types = substr(line, 7)
                sub(/^ */, "", types)
                report("pull_request trigger restricts activity types" \
                    (types == "" ? "" : " to " types) "; remove types to " \
                    "run on opened, synchronize and reopened pull requests")
            }
        }
        END { exit failed }
    ' "$workflow" || status=1
done

if ((status == 0)); then
    printf 'All %d workflows use the default pull_request activity types.\n' "$#"
fi
exit "$status"
