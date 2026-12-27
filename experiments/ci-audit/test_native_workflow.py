"""Replay the native audit steps without installing tools or using secrets."""

import os
import subprocess  # nosec B404 - replay checked-in steps with a minimal environment
import tempfile
import unittest
from pathlib import Path

import yaml


class NativeWorkflowTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.summary = self.root / "summary"
        workflow = yaml.safe_load(Path(".github/workflows/quality.yml").read_text())
        self.steps = workflow["jobs"]["native-audit"]["steps"]

    def step(self, name, **env):
        step = next(step for step in self.steps if step.get("name", "").startswith(name))
        return subprocess.run(  # nosec B603 - static workflow code, no API or secret input
            ["bash", "-eo", "pipefail", "-c", step["run"]],
            env=dict(PATH=os.environ["PATH"], RUNNER_TEMP=str(self.root), GITHUB_STEP_SUMMARY=str(self.summary), **env),
            capture_output=True,
            text=True,
            check=False,
        )

    def test_missing_token_fails_before_bootstrap(self):
        result = self.step("Check provider", CONFIGURED="false")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("CONAN_AUDIT_PROVIDER_TOKEN_CONANCENTER", result.stdout)
        self.assertFalse((self.root / "audit").exists())

    def test_provider_failure_cannot_become_a_clean_summary(self):
        binary = self.root / "audit/bin/conan"
        binary.parent.mkdir(parents=True)
        binary.write_text("#!/bin/bash\necho '{}'; exit 1\n")
        binary.chmod(0o755)
        self.assertNotEqual(self.step("Audit all").returncode, 0)
        self.assertTrue((self.root / "conan.json").is_file())
        for status, outcome, expected in (
            ("failure", "failure", "failed"),
            ("failure", "skipped", "incomplete"),
            ("success", "skipped", "inventory only"),
            ("success", "success", "clean"),
        ):
            with self.subTest(status=status, outcome=outcome):
                result = self.step("Record native", STATUS=status, RESULT=outcome)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertIn(expected, self.summary.read_text().splitlines()[-1])


if __name__ == "__main__":
    unittest.main()
