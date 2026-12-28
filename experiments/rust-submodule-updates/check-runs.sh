#!/usr/bin/env bash
# Model the seven approval-required runs created for Memory PR 224.
set -euo pipefail
export GITHUB_REPOSITORY=example/Memory PR_NUMBER=224 PR_HEAD=0123456789012345678901234567890123456789
export STATE
gh() {
    [[ $* == *"--paginate"* && $* == *"head_sha=$PR_HEAD"* ]] || return 1
    local number=$PR_NUMBER result=null status=queued
    case "$STATE" in
        empty) echo '{"workflow_runs":[]}'; return ;;
        error) return 1 ;;
        other) number=42 ;;
        partial) ;;
        malformed) echo '{}'; return ;;
        queued) ;;
        *) result="\"$STATE\""; status=completed ;;
    esac
    for path in update-rust-submodule mapped-file-interop; do
        if [[ $STATE == partial && $path == mapped-file-interop ]]; then continue; fi
        echo "{\"workflow_runs\":[{\"id\":123,\"path\":\".github/workflows/$path.yml\",\"head_sha\":\"$PR_HEAD\",
               \"pull_requests\":[{\"number\":$number}],\"conclusion\":$result,\"status\":\"$status\"}]}"
    done
}
sleep() { :; }
export -f gh sleep
for STATE in action_required failure cancelled skipped empty partial malformed other error; do
    if message=$(bash scripts/check-update-runs.sh 2>&1); then
        echo "Accepted $STATE"
        exit 1
    fi
    if [[ $STATE == action_required ]]; then
        grep -q 'Approve workflows to run' <<< "$message"
    fi
done
for STATE in queued success; do
    bash scripts/check-update-runs.sh
done
