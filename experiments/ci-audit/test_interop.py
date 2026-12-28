"""Replay the interop build with a fake compiler. Keep CTest in the native matrix."""

import os
import subprocess  # nosec B404 - local workflow fixture
import tempfile
import unittest
from pathlib import Path

import yaml


def workflow(name):
    return yaml.safe_load(Path(f".github/workflows/{name}.yml").read_text())


class InteropTest(unittest.TestCase):
    def test_only_build_the_mapper_and_preserve_failures(self):
        fixtures = workflow("mapped-file-interop")["jobs"]["fixtures"]
        step = next(s for s in fixtures["steps"] if s.get("name", "").startswith("Build C++ fixture"))
        with tempfile.TemporaryDirectory() as directory:
            cmake = Path(directory, "cmake")
            cmake.write_text('#!/bin/bash\necho "$@"\nexit "$RESULT"\n')
            cmake.chmod(0o755)
            for verbose, result in (("false", 0), ("true", 7)):
                run = subprocess.run(  # nosec B603 - checked-in command with synthetic environment
                    ["bash", "-eo", "pipefail", "-c", step["run"]],
                    env={
                        "PATH": directory + os.pathsep + os.environ["PATH"],
                        "CI_VERBOSE": verbose,
                        "RUNNER_TEMP": directory,
                        "RESULT": str(result),
                    },
                    capture_output=True,
                    text=True,
                    check=False,
                )
                self.assertIn("--target MappedFileFixture", run.stdout)
                self.assertEqual("--verbose" in run.stdout, verbose == "true")
                self.assertEqual(run.returncode, result)
                self.assertIn("MappedFileFixture", Path(directory, "mapper-build.log").read_text())
        self.assertLess(step["timeout-minutes"], fixtures["timeout-minutes"])
        self.assertTrue(any("check.sh" in s.get("run", "") for s in fixtures["steps"]))

    def test_native_suite_runs_on_all_fixture_platforms(self):
        native = workflow("cpp-test")["jobs"]["test"]
        fixtures = workflow("mapped-file-interop")["jobs"]["fixtures"]
        self.assertEqual(native["strategy"]["matrix"]["os"], fixtures["strategy"]["matrix"]["os"])
        commands = "\n".join(s.get("run", "") for s in native["steps"])
        self.assertIn("ctest --test-dir build/cpp", commands)
        self.assertIn("--no-tests=error", commands)


if __name__ == "__main__":
    unittest.main()
