#!/usr/bin/env bash
# Keep the existing command line for local checks and issue #116 fixtures.
set -euo pipefail
exec python3 "$(dirname "$0")/check-workflow-triggers.py" "$@"
