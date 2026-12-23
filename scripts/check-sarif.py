# Adapted from link-foundation/cpp-ai-driven-development-pipeline-template, d91bf24 (Unlicense).
"""Fail on CodeQL findings, incomplete analysis or tool warnings in SARIF."""

import json
import sys
from pathlib import Path


def invocation_errors(invocation):
    if not isinstance(invocation, dict):
        return ["invalid invocation"]
    errors = []
    if invocation.get("executionSuccessful") is not True:
        errors.append("execution not explicitly successful")
    code = invocation.get("exitCode", 0)
    if not isinstance(code, int) or isinstance(code, bool) or code != 0:
        errors.append("unsuccessful exit code")
    for key in ("toolExecutionNotifications", "toolConfigurationNotifications"):
        notifications = invocation.get(key, [])
        if not isinstance(notifications, list):
            errors.append(f"invalid {key}")
            continue
        for item in notifications:
            if not isinstance(item, dict) or item.get("level") not in {"note", "none"}:
                errors.append(f"failed tool diagnostic ({key})")
    return errors


def run_errors(run):
    if not isinstance(run, dict):
        return ["invalid run"]
    errors = []
    tool = run.get("tool")
    driver = tool.get("driver") if isinstance(tool, dict) else None
    if not isinstance(driver, dict) or driver.get("name") != "CodeQL":
        errors.append("missing CodeQL tool identity")
    invocations = run.get("invocations")
    if not isinstance(invocations, list) or not invocations:
        errors.append("missing or empty invocation list")
    else:
        for invocation in invocations:
            errors.extend(invocation_errors(invocation))
    results = run.get("results")
    if not isinstance(results, list):
        errors.append("missing or invalid results")
    else:
        for result in results:
            rule = result.get("ruleId", "unknown rule") if isinstance(result, dict) else "invalid result"
            errors.append(f"finding {rule}")
    return errors


def validate(payload):
    if not isinstance(payload, dict) or payload.get("version") != "2.1.0":
        return ["Expected a SARIF 2.1.0 object"]
    runs = payload.get("runs")
    if not isinstance(runs, list) or not runs:
        return ["Missing or empty SARIF runs"]
    return [f"run {index}: {error}" for index, run in enumerate(runs, 1) for error in run_errors(run)]


def main(argv=None) -> int:
    paths = [Path(arg) for arg in (sys.argv[1:] if argv is None else argv)]
    reports = []
    errors = []
    for path in paths:
        if path.is_dir():
            found = sorted(path.rglob("*.sarif"))
            if not found:
                errors.append(f"{path}: no SARIF reports")
            reports.extend(found)
        else:
            reports.append(path)
    if not paths:
        errors.append("No SARIF report paths supplied")
    for report in reports:
        try:
            payload = json.loads(report.read_text(encoding="utf-8"))
            errors.extend(f"{report}: {error}" for error in validate(payload))
        except (OSError, ValueError) as error:
            errors.append(f"{report}: unreadable SARIF: {error}")
    for error in errors:
        print(f"::error::{error.replace(chr(10), '%0A').replace(chr(13), '%0D')}")
    if not errors:
        print(f"Validated {len(reports)} complete CodeQL report(s): no findings")
    return int(bool(errors))


if __name__ == "__main__":
    sys.exit(main())
