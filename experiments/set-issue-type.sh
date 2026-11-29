#!/bin/sh
# Usage: set-issue-type.sh OWNER/REPO NUMBER Task|Bug|Feature
# Sets the organisation issue type of a GitHub issue through GraphQL.
set -eu
repo=$1; num=$2; type=$3
case $type in
  Task) tid=IT_kwDOAOaoNc4AHdUd ;;
  Bug) tid=IT_kwDOAOaoNc4AHdUf ;;
  Feature) tid=IT_kwDOAOaoNc4AHdUj ;;
  *) echo "unknown type $type" >&2; exit 1 ;;
esac
id=$(gh api "repos/$repo/issues/$num" --jq .node_id)
gh api graphql -f query='mutation($i:ID!,$t:ID!){updateIssueIssueType(input:{issueId:$i,issueTypeId:$t}){issue{number issueType{name}}}}' -f i="$id" -f t="$tid" --jq '.data.updateIssueIssueType.issue|"#\(.number) -> \(.issueType.name)"'
