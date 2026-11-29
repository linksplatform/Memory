#!/bin/sh
# Reproduces the mem-rs findings reported from issue linksplatform/Memory#94.
# Clones mem-rs at v0.6.2 (8c9fb2f) into a scratch dir, adds the review tests and runs them.
# Expected today: review_filemapped_ub, review_filemapped_shrink and review_filearray_push FAIL
# (they assert the correct behaviour); review_odd_len passes (C#-written files are readable).
set -u
here=$(cd "$(dirname "$0")" && pwd)
work=${WORK:-/tmp/mem-rs-review-$$}
git clone -q https://github.com/linksplatform/mem-rs "$work" && git -C "$work" checkout -q 8c9fb2f
cp "$here"/tests/*.rs "$work/tests/"
cd "$work" || exit 1
for t in review_filemapped_ub review_filemapped_shrink review_filearray_push review_odd_len; do
  echo "== $t"
  cargo test -j 2 --test "$t" -- --nocapture --test-threads=1 2>&1 | grep -E 'byte =|calls =|file len|pushes =|adopted|after grow|^test |test result|SIGSEGV'
done
