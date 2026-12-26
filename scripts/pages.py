"""Confirm deployment of the exact gh-pages tip without racing a second build."""

import json
import os
import re
import subprocess  # nosec B404 - fixed gh command, no shell
import sys
import time


def api(method):
    endpoint = f"repos/{os.environ['GITHUB_REPOSITORY']}/pages/builds"
    if method == "GET":
        endpoint += "/latest"
    result = subprocess.run(  # nosec B603
        ("gh", "api", "--method", method, endpoint), capture_output=True, text=True, check=False
    )
    if result.returncode:
        # Only retry reads. A timed-out POST may have queued the build.
        if method == "GET" and re.search(
            r"HTTP (429|5\d\d)|unexpected end|timeout|connection reset|unexpected EOF", result.stderr, re.IGNORECASE
        ):
            raise ConnectionError(result.stderr.strip())
        raise RuntimeError(result.stderr.strip() or f"Pages {method} failed")
    if method == "GET":
        return json.loads(result.stdout)


def wait_for_build(expected, *, pushed, verbose=False):
    """Allow a cancelled build to be superseded, but never accept another SHA."""
    requested = False
    observed = False
    misses = 0
    last = "no response"
    for attempt in range(24):
        if attempt:
            time.sleep(5)
        try:
            build = api("GET")
        except (ConnectionError, json.JSONDecodeError) as error:
            print(f"Pages status unavailable on read {attempt + 1}: {error}")
            continue

        commit, status = build["commit"], build["status"]
        state = f"{commit} is {status}"
        if status == "errored":
            state += f": {build.get('error')}"
        if verbose or last != state:
            print(f"Pages build {build.get('url', '')} for {state} (expected {expected})")
        last = state
        if commit == expected:
            if status == "built":
                return
            if status != "errored":
                observed = True
                continue
            # A cancelled build can remain latest until its replacement finishes.
            if pushed or observed or requested or attempt < 3:
                continue
        else:
            misses += 1
            if misses < 4 or observed or requested:
                continue

        # A token push need not trigger Pages. Also allow a manual rerun
        # to recover an unchanged branch whose last deployment failed.
        print(f"Requesting one Pages build for {expected}")
        api("POST")
        requested = True

    raise RuntimeError(f"Timed out waiting for Pages to build {expected}. Last observation: {last}")


if __name__ == "__main__":
    try:
        wait_for_build(sys.argv[1], pushed=sys.argv[2] == "true", verbose=os.getenv("CI_VERBOSE") == "true")
    except (RuntimeError, KeyError, OSError) as error:
        sys.exit(f"::error::{error}")
