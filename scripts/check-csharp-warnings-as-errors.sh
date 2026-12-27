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
  dotnet build "$project" --configuration Release --no-restore --no-incremental "$@" > "$log" 2>&1
}

for checked in Platform.Memory/Platform.Memory.csproj Platform.Memory.Tests/Platform.Memory.Tests.csproj; do
  value=$(dotnet msbuild "$root/csharp/$checked" -p:ContinuousIntegrationBuild=true \
    -getProperty:TreatWarningsAsErrors)
  if [[ $value != true ]]; then
    echo "::error::$checked does not treat warnings as errors in CI builds (got '$value')."
    exit 1
  fi
done

dotnet restore "$project" --locked-mode -p:NuGetAuditMode=all '-warnaserror:NU1900;NU1901;NU1902;NU1903;NU1904;NU1905' > "$log" 2>&1 || { cat "$log"; exit 1; }

if ! build -p:ContinuousIntegrationBuild=true; then
  cat "$log"
  echo '::error::The unchanged C# library does not build cleanly in CI mode.'
  exit 1
fi

# Each probe adds one warning. They run separately because a compile error
# (CS0168 in CI mode) stops emit, which also skips documentation diagnostics
# such as CS1591.
probe() {
  local code=$1 source=$2
  printf '%s\n' "$source" > "$work/Platform.Memory/WarningProbe.cs"

  if build -p:ContinuousIntegrationBuild=true; then
    cat "$log"
    echo "::error::A CI build with warning $code succeeded."
    exit 1
  fi
  if ! grep -q "error $code" "$log"; then
    cat "$log"
    echo "::error::The CI build did not report $code as an error."
    exit 1
  fi

  if ! build -p:ContinuousIntegrationBuild=false; then
    cat "$log"
    echo "::error::A local build failed on warning $code."
    exit 1
  fi
  if ! grep -q "warning $code" "$log"; then
    cat "$log"
    echo "::error::The local build did not report $code as a warning."
    exit 1
  fi
  echo "$code: error in CI builds, warning in local builds."
}

# An unused local.
probe CS0168 'namespace Platform.Memory
{
    /// <summary>Declares an unused local.</summary>
    public static class WarningProbe
    {
        /// <summary>Declares an unused local.</summary>
        public static void Probe()
        {
            int unused;
        }
    }
}'

# A public type without XML documentation.
probe CS1591 'namespace Platform.Memory
{
    public static class WarningProbe
    {
    }
}'

# A recommended .NET analyzer requires an explicit format provider.
probe CA1305 'namespace Platform.Memory
{
    /// <summary>Parses a number.</summary>
    public static class WarningProbe
    {
        /// <summary>Parses the text as a double.</summary>
        /// <param name="text">The text to parse.</param>
        /// <returns>The parsed value.</returns>
        public static double Probe(string text) => double.Parse(text);
    }
}'

echo 'CI builds fail on C# warnings and local builds keep them as warnings.'
