#!/usr/bin/env bash
# Based on the C++ template's unacquired_jobs.py. Read only API metadata.
set -euo pipefail
[[ $RUN_ID =~ ^[0-9]+$ && $ATTEMPT =~ ^[0-9]+$ ]]
api="repos/$GITHUB_REPOSITORY"
jobs=$(gh api --paginate "$api/actions/runs/$RUN_ID/attempts/$ATTEMPT/jobs?per_page=100" |
    jq -sr 'if length == 0 or any(.[]; (.jobs | type) != "array") then
            error("Expected paginated Actions job metadata")
        else .[].jobs[] end |
        select(.conclusion == "failure" or .conclusion == "cancelled") |
        if (.id | type) != "number" or (.steps | type) != "array" then
            error("Failed job has incomplete metadata")
        else . end |
        [.id, ((.steps | length) == 0 and (.runner_name // "") == "")] | @tsv')
[[ -n $jobs ]] || exit 0
while read -r job unstarted; do
    if [[ $unstarted != true ]]; then
        echo "Job $job acquired a runner or ran steps. Leaving the result intact."
        exit 0
    fi
    messages=$(gh api --paginate "$api/check-runs/$job/annotations?per_page=100" |
        jq -sr 'if length == 0 or any(.[]; type != "array") then
            error("Expected paginated check annotations")
        else .[][].message end')
    if [[ $messages != *"was not acquired by Runner"* ]]; then
        echo "No runner acquisition failure confirmed for job $job."
        exit 0
    fi
done <<< "$jobs"
if (( ATTEMPT >= 3 )); then
    echo "::error::Hosted runners unavailable after $ATTEMPT attempts. Retry run $RUN_ID when capacity returns."
    exit 1
fi
echo "Retrying unacquired jobs in run $RUN_ID after attempt $ATTEMPT."
gh run rerun "$RUN_ID" --failed --repo "$GITHUB_REPOSITORY"
