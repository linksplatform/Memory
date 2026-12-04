#!/usr/bin/env bash
# Run from a directory where dotnet selects a supported SDK. Extra arguments go to dotnet test.
set -euo pipefail
repo_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
source_file="$repo_dir/csharp/Platform.Memory/SharedMemory.cs"
probe_dir=$(mktemp -d)
cp "$source_file" "$probe_dir/SharedMemory.cs"
trap 'cp "$probe_dir/SharedMemory.cs" "$source_file"; rm -rf "$probe_dir"' EXIT
python3 - "$source_file" <<'PY'
import pathlib
import sys
path = pathlib.Path(sys.argv[1])
source = path.read_text()
assert source.count('_lock.EnterWriteLock();') == 4
assert source.count('_lock.ExitWriteLock();') == 4
path.write_text(source.replace('_lock.EnterWriteLock();', '').replace('_lock.ExitWriteLock();', ''))
PY
# Only run the managed-backend tests: the mutation cannot invalidate a native pointer.
set +e
dotnet test --project "$repo_dir/csharp/Platform.Memory.Tests/Platform.Memory.Tests.csproj" \
  --configuration Release -p:ContinuousIntegrationBuild=true "$@" -- \
  --filter-method '*EveryMutationWaitsForAnActiveReadCallback' > "$probe_dir/mutant.log" 2>&1
result=$?
set -e
cat "$probe_dir/mutant.log"
if [[ $result -eq 0 ]] || ! grep -Eq 'failed: +12' "$probe_dir/mutant.log"; then
  echo 'Expected all 12 managed-storage exclusion cases to detect the removed write lock.' >&2
  exit 1
fi
echo 'All 12 exclusion cases detected the removed write lock; the source will be restored.'
