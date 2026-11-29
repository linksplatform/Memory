#!/bin/sh
# Adds "blocked by" relations between linksplatform/Memory issues (issue #94 plan).
# Each line: BLOCKED BLOCKER [BLOCKER...]
R=linksplatform/Memory
id() { gh api "repos/$R/issues/$1" -q .id; }
while read -r blocked blockers; do
  [ -z "$blocked" ] && continue
  for b in $blockers; do
    if gh api "repos/$R/issues/$blocked/dependencies/blocked_by" -F issue_id="$(id "$b")" >/dev/null 2>/tmp/dep-err; then
      echo "#$blocked blocked by #$b"
    else
      echo "#$blocked blocked by #$b FAILED: $(cat /tmp/dep-err)"
    fi
  done
done <<'LIST'
113 114
111 113
112 113
117 113
105 100 112
104 100
21 100
48 100
22 98
100 98 108
106 98
107 93
96 101
87 101
125 101
103 97
11 110
16 120
42 92 93 116 121 122 123 124 125
LIST
