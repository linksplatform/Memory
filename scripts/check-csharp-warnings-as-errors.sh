#!/usr/bin/env bash
# Verifies the C# warning policy from csharp/Directory.Build.props:
# CI builds (ContinuousIntegrationBuild=true) fail on any compiler warning,
# local builds keep warnings as warnings.
#
# The probe builds a copy of Platform.Memory under csharp/obj, so it inherits
# the real csharp/Directory.Build.props, the repository global.json, and Git
# metadata for Source Link, without touching the tracked sources.
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
work="$root/csharp/obj/warning-probe"
rm -rf "$work"
trap 'rm -rf "$work"' EXIT
mkdir -p "$work"
cp -R "$root/csharp/Platform.Memory" "$work/Platform.Memory"
rm -rf "$work/Platform.Memory/bin" "$work/Platform.Memory/obj"
project="$work/Platform.Memory/Platform.Memory.csproj"
log="$work/build.log"

build() {
  dotnet build "$project" --configuration Release --no-restore "$@" > "$log" 2>&1
}

for checked in Platform.Memory/Platform.Memory.csproj Platform.Memory.Tests/Platform.Memory.Tests.csproj; do
  value=$(dotnet msbuild "$root/csharp/$checked" -p:ContinuousIntegrationBuild=true \
    -getProperty:TreatWarningsAsErrors)
  if [[ $value != true ]]; then
    echo "::error::$checked does not treat warnings as errors in CI builds (got '$value')."
    exit 1
  fi
done

dotnet restore "$project" --locked-mode > "$log" 2>&1 || { cat "$log"; exit 1; }

if ! build -p:ContinuousIntegrationBuild=true; then
  cat "$log"
  echo '::error::The unchanged C# library does not build cleanly in CI mode.'
  exit 1
fi

# An unused local (CS0168) and an undocumented public type (CS1591).
cat > "$work/Platform.Memory/WarningProbe.cs" <<'EOF'
namespace Platform.Memory
{
    public static class WarningProbe
    {
        /// <summary>Declares an unused local.</summary>
        public static void Probe()
        {
            int unused;
        }
    }
}
EOF

if build -p:ContinuousIntegrationBuild=true; then
  cat "$log"
  echo '::error::A CI build with compiler warnings succeeded.'
  exit 1
fi
for code in CS0168 CS1591; do
  if ! grep -q "error $code" "$log"; then
    cat "$log"
    echo "::error::The CI build did not report $code as an error."
    exit 1
  fi
done

if ! build -p:ContinuousIntegrationBuild=false; then
  cat "$log"
  echo '::error::A local build failed on warnings.'
  exit 1
fi
for code in CS0168 CS1591; do
  if ! grep -q "warning $code" "$log"; then
    cat "$log"
    echo "::error::The local build did not report $code as a warning."
    exit 1
  fi
done

echo 'CI builds fail on C# warnings; local builds keep them as warnings.'
