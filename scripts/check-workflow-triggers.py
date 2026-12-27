"""Check GitHub event and writer policies that actionlint cannot validate."""

import re
import sys
from pathlib import Path

import yaml


def check_runner(job):
    if "runs-on" not in job:
        return
    if "timeout-minutes" not in job:
        raise ValueError("set a job timeout")
    matrix = job.get("strategy", {}).get("matrix", {})
    if re.search(r"\b(ubuntu|windows|macos)-latest\b", str([job["runs-on"], matrix])):
        raise ValueError("pin the hosted runner OS")


def check(path):
    workflow = yaml.safe_load(path.read_text(encoding="utf-8"))
    # YAML 1.1 interprets an unquoted on key as True.
    events = workflow.get("on", workflow.get(True, {}))
    if isinstance(events, dict):
        for name in (events.get("workflow_run") or {}).get("workflows", []):
            if "++" in name:
                raise ValueError("GitHub cannot parse ++ in workflow_run filters")
        pr = events.get("pull_request") or {}
        if "types" in pr:
            types = pr["types"]
            if not isinstance(types, list) or set(types) != {"opened", "synchronize", "reopened", "ready_for_review"}:
                raise ValueError("keep all default pull_request activities when adding ready_for_review")

    jobs = workflow.get("jobs") or {}
    if "publish-nuget" in jobs:
        for name in ("publish-release", "verify-nuget"):
            needs = jobs.get(name, {}).get("needs", [])
            if "publish-nuget" not in (needs if isinstance(needs, list) else [needs]):
                raise ValueError(f"{name} must depend on successful NuGet publication")

    for job in [workflow, *jobs.values()]:
        check_runner(job)
        concurrency = job.get("concurrency")
        if isinstance(concurrency, dict) and concurrency.get("cancel-in-progress") not in (
            None,
            False,
            "false",
            "${{ github.event.action == 'synchronize' }}",
        ):
            raise ValueError("only cancel superseded synchronize checks")
        if (
            isinstance(concurrency, dict)
            and "queue" in concurrency
            and (concurrency["queue"] != "max" or concurrency.get("cancel-in-progress") not in (False, "false"))
        ):
            raise ValueError("queued writers require queue: max and cancel-in-progress: false")
        codeql_refs = {
            step["uses"].partition("@")[2]
            for step in job.get("steps", [])
            if step.get("uses", "").startswith("github/codeql-action/")
        }
        if len(codeql_refs) > 1:
            raise ValueError("use the same github/codeql-action revision throughout a job")
        for step in job.get("steps", []):
            if step.get("uses", "").startswith("github/codeql-action/init@"):
                options = step.get("with", {})
                if (
                    "manual" in options.get("build-mode", "")
                    and job.get("env", {}).get("CODEQL_OVERLAY_DATABASE_MODE") != "none"
                ):
                    raise ValueError("use full CodeQL databases for manually traced builds")
            if (
                step.get("uses", "").startswith("actions/checkout@")
                and step.get("with", {}).get("persist-credentials") not in (False, "false")
                and not (path.name == "prepare-release.yml" or step.get("with", {}).get("ref") == "gh-pages")
            ):
                raise ValueError("disable persisted checkout credentials in read-only steps")


if __name__ == "__main__":
    files = list(map(Path, sys.argv[1:])) or sorted(
        Path(__file__).resolve().parents[1].glob(".github/workflows/*.y*ml")
    )
    for file in files:
        try:
            check(file)
        except (ValueError, yaml.YAMLError) as error:
            sys.exit(f"{file}: {error}")
    print(f"Checked {len(files)} workflows.")
