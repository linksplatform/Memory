#!/usr/bin/env bash
set -euo pipefail

output_dir=$(mkdir -p "$1" && cd "$1" && pwd)
cpp_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
staging_dir=$(mktemp -d)
trap 'rm -rf "$staging_dir"' EXIT

cp -R "$cpp_dir/Platform.Memory" "$staging_dir/"
package_dir="$staging_dir/Platform.Memory"
cp "$cpp_dir/package/conanfile.py" "$cpp_dir/../LICENSE" "$package_dir/"
nuspec="$package_dir/Platform.Memory.TemplateLibrary.nuspec"
version=$(python3 - "$nuspec" <<'PY'
import sys
from xml.etree import ElementTree

print(ElementTree.parse(sys.argv[1]).findtext("{*}metadata/{*}version"))
PY
)

archive="platform.memory_$version.zip"
(cd "$staging_dir" && zip -qr "$archive" Platform.Memory)
mv "$staging_dir/$archive" "$output_dir/"

curl --fail --silent --show-error --location \
    https://raw.githubusercontent.com/linksplatform/Documentation/18469f4d033ee9a5b7b84caab9c585acab2ac519/doc/Avatar-rainbow-icon-64x64.png \
    -o "$package_dir/icon.png"
curl --fail --silent --show-error --location \
    https://raw.githubusercontent.com/linksplatform/Files/ed0dc702f52d56d80ea2f19c93df5cf2fdcbccbf/TemplateLibrary.targets \
    -o "$package_dir/Platform.Memory.TemplateLibrary.targets"
dotnet pack "$nuspec" --output "$output_dir" >&2

printf 'version=%s\narchive=%s\n' "$version" "$archive"
