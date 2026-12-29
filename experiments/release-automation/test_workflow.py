"""Check release ordering on the actual workflows, including the main-only jobs."""

import subprocess  # nosec B404 - replay checked-in steps with fixture credentials
import tempfile
import unittest
from pathlib import Path

import yaml


def jobs(name):
    return yaml.safe_load(Path(f".github/workflows/{name}.yml").read_text())["jobs"]


def replay(step, **env):
    return subprocess.run(  # nosec B603 - static workflow code with no inherited secrets
        ["/bin/bash", "-ec", step["run"]], env=env, capture_output=True, text=True, check=False
    )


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
        login = next(step for step in steps if step.get("uses", "").startswith("NuGet/login@"))
        oidc = "steps.plan.outputs.needed == 'true' && vars.NUGET_USER != ''"
        self.assertEqual(login["if"], oidc)
        self.assertEqual(login["id"], "login")
        exchange = next(step for step in steps if "AUTHENTICATED" in step.get("env", {}))
        self.assertEqual(exchange["if"], f"always() && {oidc}")
        self.assertEqual(
            exchange["env"]["AUTHENTICATED"],
            "${{ steps.login.outcome == 'success' && steps.login.outputs.NUGET_API_KEY != '' }}",
        )
        self.assertFalse(exchange.get("continue-on-error"))
        for authenticated, expected in (("true", 0), ("false", 1)):
            result = replay(exchange, AUTHENTICATED=authenticated)
            self.assertEqual(result.returncode, expected)

    def test_only_static_keys_probe_an_older_version(self):
        steps = jobs("prepare-release")["authenticate"]["steps"]
        (scope,) = [step for step in steps if "check-nuget.sh" in step.get("run", "")]
        self.assertEqual(scope["if"], "steps.plan.outputs.needed == 'true' && vars.NUGET_USER == ''")
        self.assertEqual(scope["env"]["NUGET_TOKEN"], "${{ secrets.nuget-token }}")
        self.assertFalse(scope.get("continue-on-error"))

    def test_missing_key_and_rejected_upload_fail_publication(self):
        steps = yaml.safe_load(Path(".github/actions/publish-nuget/action.yml").read_text())["runs"]["steps"]
        push = next(step for step in steps if "dotnet nuget push" in step.get("run", ""))
        self.assertFalse(push.get("continue-on-error"))
        self.assertIn("inputs.nuget-user == '' && inputs.nuget-token", push["env"]["NUGET_API_KEY"])
        with tempfile.TemporaryDirectory() as directory:
            dotnet = Path(directory) / "dotnet"
            dotnet.write_text('#!/bin/bash\necho "$1 $2 $3"\nexit "$PUSH_STATUS"\n')
            dotnet.chmod(0o755)
            for key, status, expected in (("", "0", 1), ("fixture", "1", 1), ("fixture", "0", 0)):
                with self.subTest(key=key, status=status):
                    result = replay(
                        push, PATH=directory, NUGET_API_KEY=key, NUGET_PACKAGE="test.nupkg", PUSH_STATUS=status
                    )
                    self.assertEqual(result.returncode, expected, result.stderr)
                    self.assertEqual("nuget push test.nupkg" in result.stdout, bool(key))

    def test_code_tests_survive_a_registry_denial(self):
        self.assertEqual(jobs("csharp")["test"]["if"], "${{ !cancelled() }}")
        self.assertNotIn("needs", jobs("cpp-test")["test"])

    def test_both_packages_wait_for_preflight_and_verification(self):
        for name, package, build in (
            ("csharp", "Platform.Memory", "pack"),
            ("deploy-cpp", "Platform.Memory.TemplateLibrary", "build"),
        ):
            workflow = jobs(name)
            with self.subTest(name=name):
                self.assertTrue(workflow["prepare-release"]["uses"].endswith("/prepare-release.yml"))
                publish = workflow["publish-nuget"]
                self.assertIn("prepare-release", publish["needs"])
                actions = [step.get("uses") for step in publish["steps"]]
                self.assertLess(
                    actions.index("$/.github/actions/verify-artifact"), actions.index("$/.github/actions/publish-nuget")
                )
                verify = workflow["verify-nuget"]
                self.assertIn("publish-nuget", verify["needs"])
                download = next(step for step in verify["steps"] if "verify-nuget.sh" in step.get("run", ""))
                self.assertEqual(download["env"]["VERSION"], "${{ needs." + build + ".outputs.version }}")
                self.assertEqual(download["run"], f'bash scripts/verify-nuget.sh {package} "$VERSION"')
                self.assertIn("verify-nuget", workflow["publish-release"]["needs"])


if __name__ == "__main__":
    unittest.main()
