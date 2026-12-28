"""Check release ordering on the actual workflows, including the main-only jobs."""

import unittest
from pathlib import Path

import yaml


def jobs(name):
    return yaml.safe_load(Path(f".github/workflows/{name}.yml").read_text())["jobs"]


class ReleaseWorkflowTest(unittest.TestCase):
    def test_failed_credentials_cannot_consume_fragments(self):
        release = jobs("prepare-release")
        self.assertEqual(release["prepare"].get("needs"), "authenticate")
        self.assertEqual(release["prepare"]["if"], "needs.authenticate.outputs.needed == 'true'")
        auth = release["authenticate"]
        self.assertEqual(auth["permissions"]["contents"], "read")
        self.assertNotIn("needs", auth)
        self.assertEqual(auth["outputs"]["needed"], "${{ steps.plan.outputs.needed }}")
        steps = auth["steps"]
        self.assertTrue(any("release.py plan" in step.get("run", "") for step in steps))
        self.assertTrue(any(step.get("uses", "").startswith("NuGet/login@") for step in steps))
        scope = next(step for step in steps if "check-nuget.sh" in step.get("run", ""))
        self.assertEqual(scope["if"], "steps.plan.outputs.needed == 'true'")
        self.assertFalse(scope.get("continue-on-error"))

    def test_code_tests_survive_a_registry_denial(self):
        self.assertEqual(jobs("csharp")["test"]["if"], "${{ !cancelled() }}")
        self.assertNotIn("needs", jobs("cpp-test")["test"])

    def test_both_packages_wait_for_preflight_and_verification(self):
        for name in ("csharp", "deploy-cpp"):
            workflow = jobs(name)
            with self.subTest(name=name):
                self.assertTrue(workflow["prepare-release"]["uses"].endswith("/prepare-release.yml"))
                self.assertIn("prepare-release", workflow["publish-nuget"]["needs"])
                self.assertIn("verify-nuget", workflow["publish-release"]["needs"])


if __name__ == "__main__":
    unittest.main()
