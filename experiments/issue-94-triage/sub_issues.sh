#!/bin/sh
# Attaches every open related issue (Memory + mem-rs reports) as a sub-issue of linksplatform/Memory#94.
P=linksplatform/Memory
add() { # REPO NUMBER
  sid=$(gh api "repos/$1/issues/$2" -q .id)
  if gh api "repos/$P/issues/94/sub_issues" -F sub_issue_id="$sid" >/dev/null 2>/tmp/sub-err; then echo "added $1#$2"
  else echo "$1#$2 FAILED: $(cat /tmp/sub-err)"; fi
}
for n in 11 15 16 21 22 42 48 49 67 75 87 88 89 90 92 93 $(seq 96 125); do add "$P" "$n"; done
for n in 46 47 48 49 50; do add linksplatform/mem-rs "$n"; done
