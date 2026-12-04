#!/usr/bin/env bash
set -euo pipefail

if [ "$#" -ne 3 ]; then
    echo "Usage: $0 <recipe-folder> <version> <output-directory>" >&2
    exit 2
fi

cpp_dir="$(cd "$(dirname "$0")" && pwd)"
version="$2"
output_dir="$(realpath -m "$3")"
mkdir -p "$output_dir"

work_dir="$(mktemp -d)"
trap 'rm -rf "$work_dir"' EXIT
recipe="$work_dir/recipe"
cp -R "$1/all" "$recipe"
patch --directory="$recipe" --strip=1 < "$cpp_dir/platform.memory-release.patch"

# Export the checkout with the recipe so it can build before the release exists.
rm "$recipe/conandata.yml"
mkdir "$recipe/src"
shopt -s nullglob
sources=("$cpp_dir"/Platform.Memory/*.{h,hpp,cpp})
cp "${sources[@]}" "$cpp_dir/../LICENSE" "$recipe/src/"
# Exercise typed shared storage and the package's transitive threading linkage.
cp "$cpp_dir/../examples/cpp-typed-memory/main.cpp" "$recipe/test_package/test_package.cpp"

conan create "$recipe" --version "$version" --build=missing -s:h compiler.cppstd=23 --lockfile="$cpp_dir/conan.lock"
archive="$output_dir/platform.memory_$version.conan.tgz"
reference="platform.memory/$version"
conan cache save "$reference:*" --file "$archive" --format=json > "$work_dir/packages.json"

export CONAN_HOME="$work_dir/restored"
conan cache restore "$archive"
conan cache check-integrity "$reference:*"

# Verify the publishable archive contains the exact checkout files.
package_id=$(jq -er --arg ref "$reference" '."Local Cache"[$ref].revisions[].packages | keys[]' "$work_dir/packages.json")
package_dir=$(conan cache path "$reference:$package_id")
cmp "$recipe/src/LICENSE" "$package_dir/licenses/LICENSE"
for source in "${sources[@]}"; do
    cmp "$source" "$package_dir/include/${source##*/}"
done

# Keep the flat source archive used by the Conan Center Index recipe.
(cd "$cpp_dir" && zip -q -r "$output_dir/platform.memory_$version.zip" Platform.Memory)
