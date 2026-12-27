"""Build the full Conan SBOM and validate provider coverage (conan-io/conan#20669)."""

import json
import re
import sys
from pathlib import Path


def components(lock):
    refs = set()
    for group, items in lock.items():
        if group.endswith("requires"):
            if not isinstance(items, list):
                raise ValueError(f"Expected a list of locked references in {group}")
            for item in items:
                raw = item[0] if isinstance(item, list) and item else item
                ref = raw.partition("#")[0] if isinstance(raw, str) else ""
                # Only unqualified ConanCenter references map to the PURLs below.
                if not re.fullmatch(r"[A-Za-z0-9_.+-]+/[A-Za-z0-9_.+-]+", ref):
                    raise ValueError(f"Invalid or unsupported ConanCenter reference in {group}: {ref!r}")
                refs.add(ref)
    if not refs:
        raise ValueError("No locked Conan requirements found")
    return sorted(refs)


def validate(refs, report):
    if not isinstance(report, dict) or not isinstance(report.get("data"), dict):
        raise TypeError("Missing Conan audit data")
    if any(report.get(key) for key in ("conan_error", "error", "errors")):
        raise ValueError("Conan returned provider errors. Check the token and the provider report.")
    for ref in refs:
        verdict = report["data"].get(ref)
        if not isinstance(verdict, dict) or verdict.get("error") or verdict.get("errors"):
            raise ValueError(f"{ref} was not scanned. See the provider report.")
        findings = verdict.get("vulnerabilities")
        count = findings.get("totalCount") if isinstance(findings, dict) else None
        if not isinstance(count, int) or isinstance(count, bool) or count != 0 or findings.get("edges") != []:
            raise ValueError(f"{ref} has vulnerabilities or an incomplete audit. See the provider report.")


if __name__ == "__main__":
    refs = components(json.loads(Path("cpp/conan.lock").read_text()))
    if len(sys.argv) == 1:
        packages = [
            {"type": "library", "name": ref.split("/")[0], "purl": "pkg:conan/" + ref.replace("/", "@", 1)}
            for ref in refs
        ]
        print(json.dumps({"bomFormat": "CycloneDX", "specVersion": "1.5", "version": 1, "components": packages}))
    else:
        try:
            validate(refs, json.loads(Path(sys.argv[1]).read_text()))
        except (TypeError, ValueError) as error:
            sys.exit(f"::error::Native audit failed: {error}")
        print(f"Checked {len(refs)} locked Conan dependencies.")
