#!/usr/bin/env bash
# Run the same compatibility check on PR pins and proposed weekly updates.
set -euo pipefail

rustup toolchain install --no-self-update
python3 scripts/prepare-rust.py
if [[ ${1:-} == --update ]]; then
    cargo update --workspace
fi
cargo build --locked -p mapped_file_fixture
fixtures=$(mktemp -d)
trap 'rm -rf "$fixtures"' EXIT
target/debug/mapped_file_fixture write "$fixtures"
target/debug/mapped_file_fixture read "$fixtures"
echo "The Rust fixture wrote and reopened all four lengths."
