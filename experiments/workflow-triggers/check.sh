#!/usr/bin/env bash
# Regression test for scripts/check-workflow-triggers.sh (issue #116).
set -euo pipefail

checker=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)/scripts/check-workflow-triggers.sh
fixture=$(mktemp -d)
trap 'rm -rf "$fixture"' EXIT

expect() {
    local name=$1 expected=$2 file="$fixture/$1.yml" actual=0
    cat > "$file"
    bash "$checker" "$file" > "$fixture/output" 2>&1 || actual=$?
    if [[ $expected == pass && $actual != 0 || $expected == fail && $actual == 0 ]]; then
        printf 'FAIL (%s): expected %s, checker exited %s:\n' "$name" "$expected" "$actual" >&2
        cat "$fixture/output" >&2
        exit 1
    fi
    printf 'ok (%s): %s\n' "$name" "$expected"
}

# The configuration reported in issue #116.
expect edited-only fail <<'YAML'
name: Test cpp
on:
  push:
    branches:
      - 'main'
  pull_request:
    types:
      - edited
    branches:
      - 'main'
jobs:
  main:
    uses: linksplatform/Workflows/.github/workflows/cpp-test.yml@main
YAML

expect flow-types fail <<'YAML'
on:
  pull_request:
    branches: [main]
    types: [opened, edited, synchronize, reopened]  # still not the defaults
jobs: {}
YAML

expect inline-mapping fail <<'YAML'
on: {pull_request: {types: [edited]}}
jobs: {}
YAML

expect default-types pass <<'YAML'
on:
  push:
    branches: [main]
  pull_request:
    branches: [main]
    paths:
      - 'cpp/**'
  # types: [edited] in a comment is ignored
jobs:
  test:
    steps:
      - run: |
          echo "types: [edited] outside the trigger is ignored"
YAML

expect bare-trigger pass <<'YAML'
on:
  pull_request:
  workflow_dispatch:
    inputs:
      types:
        type: string
jobs: {}
YAML

expect event-list pass <<'YAML'
on: [push, pull_request]
jobs: {}
YAML

expect quoted-activity fail <<'YAML'
'on':
  'pull_request':
    'types': [edited]
YAML

expect unrelated-types pass <<'YAML'
on: {push: {}, issues: {types: [opened]}, pull_request: {}}
YAML

expect with-ready pass <<'YAML'
on: {pull_request: {types: [opened, synchronize, reopened, ready_for_review]}}
YAML

expect cancel-ready fail <<'YAML'
on: {pull_request: {types: [opened, synchronize, reopened, ready_for_review]}}
concurrency: {group: lint, cancel-in-progress: true}
jobs: {}
YAML

expect floating-matrix fail <<'YAML'
on: push
jobs:
  test:
    runs-on: ${{ matrix.os }}
    strategy: {matrix: {os: [ubuntu-26.04, windows-latest]}}
    timeout-minutes: 5
YAML

expect cancel-writer fail <<'YAML'
on: push
jobs:
  publish:
    concurrency: {group: publish, queue: max, cancel-in-progress: true}
YAML

expect invalid-queue fail <<'YAML'
on: push
concurrency: {group: publish, queue: many, cancel-in-progress: false}
YAML

expect mixed-codeql fail <<'YAML'
on: push
jobs:
  scan:
    steps:
      - uses: github/codeql-action/init@v4.39.5
      - uses: github/codeql-action/analyze@v4.39.7
YAML

expect manual-overlay fail <<'YAML'
on: push
jobs:
  scan:
    steps:
      - uses: github/codeql-action/init@v4
        with:
          build-mode: manual
YAML

expect invalid-run-filter fail <<'YAML'
on:
  workflow_run:
    workflows: ['C++ file array regression']
YAML

# The December 4 workflows published GitHub releases despite NuGet returning HTTP 403.
expect premature-release fail <<'YAML'
on: push
jobs:
  publish-nuget: {}
  publish-release:
    needs: [build, sanitizers]
YAML

expect missing-public-check fail <<'YAML'
on: push
jobs:
  publish-nuget: {}
  publish-release:
    needs: [pack, publish-nuget]
YAML

bash "$checker"
