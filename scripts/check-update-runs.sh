#!/usr/bin/env bash
# Check registration, not eventual test success. A workflow-created PR can
# have zero check runs while all its Actions runs require human approval.
set -euo pipefail
[[ $PR_NUMBER =~ ^[1-9][0-9]*$ && $PR_HEAD =~ ^[0-9a-f]{40}$ ]]
api="repos/$GITHUB_REPOSITORY/actions/runs?event=pull_request&head_sha=$PR_HEAD&per_page=100"
for attempt in {1..6}; do
    result=$(gh api --paginate "$api" | jq -sr --arg sha "$PR_HEAD" --argjson pr "$PR_NUMBER" '
        if length == 0 or any(.[]; (.workflow_runs | type) != "array") then
            error("Expected Actions run metadata")
        else
            [.[] | .workflow_runs[] | select(.head_sha == $sha and any(.pull_requests[]; .number == $pr))]
            | group_by(.path) | map(max_by(.id))
            | if any(.[]; .conclusion == "action_required") then "approval"
              else map(select(.path == ".github/workflows/update-rust-submodule.yml" or
                              .path == ".github/workflows/mapped-file-interop.yml"))
              | if length < 2 then "missing"
                elif all(.[]; (.status == "completed" and .conclusion == "success") or
                              (.conclusion == null and (.status == "queued" or .status == "in_progress"))) then "started"
                else "failed" end
              end
        end')
    if [[ ${CI_VERBOSE:-} == true ]]; then echo "PR #$PR_NUMBER $PR_HEAD attempt $attempt/6: $result"; fi
    case "$result" in
        started) echo "Rust and interop checks registered for PR #$PR_NUMBER. Check their results before merging."; exit 0 ;;
        approval)
            echo "::error::Review PR #$PR_NUMBER and select Approve workflows to run. For unattended updates configure RUST_UPDATE_APP_CLIENT_ID and RUST_UPDATE_APP_PRIVATE_KEY."
            exit 1 ;;
        missing) if (( attempt < 6 )); then sleep 5; fi ;;
        *) break ;;
    esac
done
echo "::error::Rust or interop checks missing or unsuccessful for PR #$PR_NUMBER at $PR_HEAD. Inspect the PR's Actions runs before merging."
exit 1
