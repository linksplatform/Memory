"""Compare the issue baseline and current locks with stable registry versions."""

import concurrent.futures
import json
import re
import subprocess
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

    paths = (
        subprocess.check_output(
            ["git", "ls-tree", "-r", "--name-only", ref, "--", "csharp", "examples"],
            text=True,
        ).splitlines()
        if ref
        else Path().glob("*/*/packages.lock.json")
    )
    for path in paths:
        if Path(path).name != "packages.lock.json":
            continue
        for packages in json.loads(read(path, ref))["dependencies"].values():
            for name, info in packages.items():
                if "resolved" in info:
                    add("NuGet", name, info["resolved"])
    if ref:
        # The baseline CLI embeds packages outside the project lockfiles.
        docfx = json.loads(read(".config/dotnet-tools.json", ref))["tools"]["docfx"][
            "version"
        ]
        add("NuGet", "docfx", docfx)
        bundle, version, prefix = "docfx", docfx, "tools/net11.0/any/"
    else:
        bundle = "microsoft.codeanalysis.workspaces.msbuild"
        (version,) = pins["NuGet", "Microsoft.CodeAnalysis.Workspaces.MSBuild"]
        prefix = "contentFiles/any/any/BuildHost-netcore/"
    archive = get(
        f"https://api.nuget.org/v3-flatcontainer/{bundle}/{version}/{bundle}.{version}.nupkg"
    )
    with ZipFile(BytesIO(archive)) as tool:
        for path in tool.namelist():
            if path.startswith(prefix) and path.endswith(".deps.json"):
                for package, info in json.loads(tool.read(path))["libraries"].items():
                    if info["type"] == "package":
                        add("NuGet", *package.split("/"))
    for line in read("cpp/requirements.txt", ref).splitlines():
        add("PyPI", *line.split("=="))
    for path in Path(".github").rglob("*.yml"):
        for name, version in re.findall(
            r"uses: ([\w./-]+)@\w+ # (v[\d.]+)", read(path, ref)
        ):
            add("Actions", name, version)
    for pkg in tomllib.loads(read("Cargo.lock", ref))["package"]:
        if "source" in pkg:
            add("Cargo", pkg["name"], pkg["version"])
    return pins


def get(url):
    return subprocess.check_output(["curl", "-fsSL", "--retry", "2", url])


def latest(key):
    group, name = key
    if group == "Actions":
        return subprocess.check_output(
            ["gh", "api", f"repos/{name}/releases/latest", "--jq", ".tag_name"],
            text=True,
        ).strip()
    if group == "PyPI":
        return json.loads(get(f"https://pypi.org/pypi/{name}/json"))["info"]["version"]
    if group == "NuGet":
        versions = json.loads(
            get(f"https://api.nuget.org/v3-flatcontainer/{name.lower()}/index.json")
        )["versions"]
        return next(v for v in reversed(versions) if "-" not in v)
    prefix = (
        str(len(name))
        if len(name) < 3
        else "3/" + name[0]
        if len(name) == 3
        else name[:2] + "/" + name[2:4]
    )
    versions = map(
        json.loads, get(f"https://index.crates.io/{prefix}/{name}").splitlines()
    )
    return max(
        (v["vers"] for v in versions if "-" not in v["vers"] and not v["yanked"]),
        key=lambda v: tuple(map(int, v.split("+")[0].split("."))),
    )


def pins(data, key):
    return ", ".join(sorted(data.get(key, []))) or "—"


before, after = inventory("807e948"), inventory(None)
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
            print(
                f"\n## {group}\n\n| Dependency | 807e948 | PR | Latest stable |\n| --- | --- | --- | --- |"
            )

        print(
            f"| {key[1]} | {pins(before, key)} | {pins(after, key)} | {version} |",
            flush=True,
        )
