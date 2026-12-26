"""Compare the issue baseline and current locks with stable registry versions."""

import concurrent.futures
import json
import re
import subprocess
import sys
import tomllib
from datetime import UTC, datetime
from io import BytesIO
from pathlib import Path
from zipfile import ZipFile


def read(path, ref):
    if ref:
        return subprocess.check_output(["git", "show", f"{ref}:{path}"]).decode()
    return Path(path).read_text()


def inventory(ref):
    pins = {}

    def add(group, name, version):
        pins.setdefault((group, name), set()).add(version)

    paths = subprocess.check_output(
        ["git", "ls-tree", "-r", "--name-only", ref] if ref else ["git", "ls-files"], text=True
    ).splitlines()
    for path in paths:
        if path.startswith(".github/") and path.endswith((".yml", ".yaml")):
            for name, version in re.findall(
                r"uses: (?:docker://)?([\w.-]+/[\w.-]+)[^@ ]*@\S+ # (v[\d.]+)", read(path, ref)
            ):
                add("Actions", name, version)
        if path.endswith("/gcc-linux-64.lock"):
            for line in read(path, ref).splitlines():
                if line.startswith(("#", "@EXPLICIT")) or not line:
                    continue
                url, digest = line.split("#")
                if not url.startswith("https://conda.anaconda.org/conda-forge/") or not re.fullmatch(
                    "[a-f0-9]{64}", digest
                ):
                    raise ValueError(f"Expected a conda-forge package with SHA-256 in {path}")
                name, version, _ = Path(url).name.rsplit("-", 2)
                add("Conda", name, version)
        if path.endswith("/requirements.txt"):
            for line in read(path, ref).splitlines():
                add("PyPI", *line.split("=="))
        if Path(path).name != "packages.lock.json":
            continue
        for packages in json.loads(read(path, ref))["dependencies"].values():
            for name, info in packages.items():
                if "resolved" in info:
                    add("NuGet", name, info["resolved"])
    for name, version in bundled_packages(paths, ref, pins):
        add("NuGet", name, version)
    for pkg in tomllib.loads(read("Cargo.lock", ref))["package"]:
        if "source" in pkg:
            add("Cargo", pkg["name"], pkg["version"])
    return pins


def bundled_packages(paths, ref, pins):
    """Include the private dependency graph shipped in the documentation tool."""
    if ".config/dotnet-tools.json" in paths:
        version = json.loads(read(".config/dotnet-tools.json", ref))["tools"]["docfx"]["version"]
        yield "docfx", version
        bundle, prefix = "docfx", "tools/net11.0/any/"
    else:
        bundle = "microsoft.codeanalysis.workspaces.msbuild"
        (version,) = pins["NuGet", "Microsoft.CodeAnalysis.Workspaces.MSBuild"]
        prefix = "contentFiles/any/any/BuildHost-netcore/"
    archive = get(f"https://api.nuget.org/v3-flatcontainer/{bundle}/{version}/{bundle}.{version}.nupkg")
    with ZipFile(BytesIO(archive)) as tool:
        for path in tool.namelist():
            if path.startswith(prefix) and path.endswith(".deps.json"):
                for package, info in json.loads(tool.read(path))["libraries"].items():
                    if info["type"] == "package":
                        yield package.split("/")


def get(url):
    return subprocess.check_output(["curl", "-fsSL", "--retry", "2", url])


def newest_action(releases):
    tags = (release["tag_name"] for release in releases if not release["prerelease"] and not release["draft"])
    return max(
        (tag for tag in tags if re.fullmatch(r"v\d+\.\d+\.\d+", tag)),
        key=lambda tag: tuple(map(int, tag[1:].split("."))),
    )


def latest(key):
    group, name = key
    if group == "Actions":
        # The CodeQL repository publishes multiple action majors and CLI bundles together.
        return newest_action(json.loads(get(f"https://api.github.com/repos/{name}/releases")))
    if group == "Conda":
        return json.loads(get(f"https://api.anaconda.org/package/conda-forge/{name}"))["latest_version"]
    if group == "PyPI":
        return json.loads(get(f"https://pypi.org/pypi/{name}/json"))["info"]["version"]
    if group == "NuGet":
        versions = json.loads(get(f"https://api.nuget.org/v3-flatcontainer/{name.lower()}/index.json"))["versions"]
        return next(v for v in reversed(versions) if "-" not in v)
    prefix = str(len(name)) if len(name) < 3 else "3/" + name[0] if len(name) == 3 else name[:2] + "/" + name[2:4]
    versions = map(json.loads, get(f"https://index.crates.io/{prefix}/{name}").splitlines())
    return max(
        (v["vers"] for v in versions if "-" not in v["vers"] and not v["yanked"]),
        key=lambda v: tuple(map(int, v.split("+")[0].split("."))),
    )


def pins(data, key):
    return ", ".join(sorted(data.get(key, []))) or "—"


if __name__ == "__main__":
    baseline = sys.argv[1] if len(sys.argv) > 1 else "807e948"
    if not re.fullmatch(r"[a-fA-F0-9]{7,40}", baseline):
        sys.exit("Pass a baseline commit SHA (7 to 40 hexadecimal digits)")
    before, after = inventory(baseline), inventory(None)
    keys = sorted(before.keys() | after.keys())
    group = None
    print("<!-- markdownlint-disable MD013 MD043 -->")
    print("# Registry inventory")
    print(f"\nStable registry versions queried on {datetime.now(UTC).date()}.")
    print("See [analysis and exceptions](research.md) for sources and constraints.")
    with concurrent.futures.ThreadPoolExecutor(4) as pool:
        for key, version in zip(keys, pool.map(latest, keys)):
            if key[0] != group:
                group = key[0]
                print(f"\n## {group}\n\n| Dependency | {baseline} | PR | Latest stable |\n| --- | --- | --- | --- |")

            print(
                f"| {key[1]} | {pins(before, key)} | {pins(after, key)} | {version} |",
                flush=True,
            )
