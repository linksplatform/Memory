"""Build the full Conan SBOM and validate provider coverage (conan-io/conan#20669)."""

import json
import sys
from pathlib import Path


def components(lock):
    refs = set()
    for group, items in lock.items():
        if group.endswith("requires"):
            for item in items:
                ref = item if isinstance(item, str) else item[0]
                refs.add(ref.split("#")[0])
    if not refs:
        raise ValueError("No locked Conan requirements found")
    return sorted(refs)


def validate(refs, report):
    if not isinstance(report, dict) or not isinstance(report.get("data"), dict):
        raise ValueError("Missing Conan audit data")
    if report.get("conan_error") or report.get("error"):
        raise ValueError(report.get("conan_error") or report["error"])
    for ref in refs:
        verdict = report["data"].get(ref)
        if not isinstance(verdict, dict) or verdict.get("error"):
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
        validate(refs, json.loads(Path(sys.argv[1]).read_text()))
        print(f"Checked {len(refs)} locked Conan dependencies.")
