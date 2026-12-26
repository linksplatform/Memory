"""Reconcile redundant workspace metadata in CI."""

import re
import tomllib
from pathlib import Path


def workspace_manifest(source, root):
    """Remove only redundant metadata until linksplatform/mem-rs#60 is fixed."""
    member = tomllib.loads(source)
    package = member["package"]
    if "homepage" in package and package["homepage"] == package.get("repository"):
        del package["homepage"]
        source = re.sub(r"^homepage\s*=.*\n", "", source, count=1, flags=re.MULTILINE)
    if "profile" in member:
        if member["profile"] != root.get("profile"):
            raise ValueError("Reconcile mem-rs profile changes with the root Cargo.toml before updating")
        del member["profile"]
        source = re.sub(r"^\[profile\.release\]\n[^[]*", "", source, count=1, flags=re.MULTILINE)
    if tomllib.loads(source) != member:
        raise ValueError("Unexpected change to the mem-rs manifest")
    return source


if __name__ == "__main__":
    path = Path("rust/Cargo.toml")
    source = path.read_text(encoding="utf-8")
    normalized = workspace_manifest(source, tomllib.loads(Path("Cargo.toml").read_text()))
    if normalized != source:
        path.write_text(normalized, encoding="utf-8")
