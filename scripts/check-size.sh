#!/usr/bin/env bash
# Check the index so pre-commit sees exactly the files being committed.
set -euo pipefail
git ls-files -z '*.md' '*.cs' '*.csproj' '*.cpp' '*.h' '*.hpp' '*.c' '*.rs' '*.py' '*.sh' \
    '*.yml' '*.yaml' '*.toml' 'CMakeLists.txt' '*/CMakeLists.txt' |
    xargs -0 git grep --cached -I -c -e '^' -- | awk -F: '
        { limit = $1 ~ /\.md$/ ? 2500 : 1500 }
        $NF > limit { print $1 " has " $NF " lines (limit " limit ")"; failed = 1 }
        END { exit failed }
    '
