#!/usr/bin/env python3
"""Exercise the release commands against disposable Git repositories."""

import json
import os
import shutil
import subprocess  # nosec B404 - Commands run in a disposable test repository.
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
RELEASE = ROOT / "scripts/release.py"
MANIFESTS = (
    "csharp/Platform.Memory/Platform.Memory.csproj",
    "cpp/Platform.Memory/Platform.Memory.TemplateLibrary.nuspec",
)


class ReleaseTest(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.working = Path(temporary.name)
        self.repo = self.working / "repo"
        self.repo.mkdir()
        self.git("init", "-b", "main")
        self.git("config", "user.name", "Release test")
        self.git("config", "user.email", "release@example.invalid")
        for path in (*MANIFESTS, "CHANGELOG.md", "changelog.d/README.md"):
            destination = self.repo / path
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / path, destination)
        self.commit()

    def run_command(self, command, *, check=False, **options):
        return subprocess.run(command, check=check, cwd=self.repo, capture_output=True, text=True, **options)  # nosec B603

    def git(self, *args):
        return self.run_command(("git", *args), check=True).stdout.strip()

    def release(self, *args, **options):
        result = self.run_command((sys.executable, RELEASE, *args), **options)
        if result.returncode:
            self.fail(result.stdout + result.stderr)
        return result.stdout.strip()

    def write(self, path, text):
        (self.repo / path).write_text(text, encoding="utf-8")

    def read(self, path):
        return (self.repo / path).read_text(encoding="utf-8")

    def commit(self):
        self.git("add", "--all")
        self.git("commit", "-m", "Test input")
        return self.git("rev-parse", "HEAD")

    def add_origin(self):
        remote = self.working / "remote.git"
        self.git("init", "--bare", "-b", "main", str(remote))
        self.git("remote", "add", "origin", str(remote))
        self.git("push", "origin", "main")

    def test_pr_needs_a_new_fragment_for_each_changed_package(self):
        self.write("changelog.d/old.csharp.patch.md", "This was already on main.\n")
        base = self.commit()
        self.write("README.md", "Repository documentation.\n")
        self.release("check", base, self.commit())
        self.write("csharp/Platform.Memory/Example.cs", "// A package change.\n")
        self.write("cpp/Platform.Memory/Example.h", "// A second package change.\n")
        self.write("changelog.d/old.csharp.patch.md", "Editing an existing fragment is insufficient.\n")
        self.write("changelog.d/new.cpp.patch.md", "Update the C++ package.\n")
        failure = self.run_command((sys.executable, RELEASE, "check", base, self.commit()))
        self.assertNotEqual(failure.returncode, 0)
        self.assertIn("Add a changelog fragment for csharp", failure.stderr)
        self.write("changelog.d/new.csharp.patch.md", " \n")
        failure = self.run_command((sys.executable, RELEASE, "check", base, self.commit()))
        self.assertNotEqual(failure.returncode, 0)
        self.assertIn("non-empty changelog entry", failure.stderr)
        self.write("changelog.d/new.csharp.patch.md", "Update the C# package.\n")
        self.release("check", base, self.commit())

    def test_fragment_does_not_authorize_manual_version_edits(self):
        for target, manifest in zip(("csharp", "cpp"), MANIFESTS):
            base = self.git("rev-parse", "HEAD")
            self.write(f"changelog.d/new.{target}.patch.md", "Fix a defect.")
            self.write(manifest, self.read(manifest).replace(self.release("version", target), "99.99.99"))
            result = self.run_command((sys.executable, RELEASE, "check", base, self.commit()))
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("request the version bump", result.stderr)

    def test_prepare_rejects_unrelated_staged_changes(self):
        self.write("changelog.d/1.cpp.patch.md", "A patch.")
        original = self.commit()
        self.add_origin()
        self.write("unrelated", "Must stay local.")
        self.git("add", "unrelated")
        result = self.run_command((sys.executable, RELEASE, "prepare", "cpp"))
        self.assertIn("unexpected release files", result.stderr)
        self.assertEqual(self.git("rev-parse", "origin/main"), original)

    def test_push_failures_preserve_the_actual_reason(self):
        self.write("changelog.d/1.cpp.patch.md", "A patch.")
        self.commit()
        self.add_origin()
        hook = self.working / "remote.git/hooks/pre-receive"
        for reason in ("GH006 (non-fast-forward)", "GH013 (fetch first)", "Storage unavailable"):
            hook.write_text(f'#!/bin/sh\necho "{reason}" >&2\nexit 1\n', encoding="utf-8")
            hook.chmod(0o755)
            result = self.run_command((sys.executable, RELEASE, "prepare", "cpp"))
            self.assertNotEqual(result.returncode, 0)
            self.assertIn(reason, result.stderr)
            self.assertNotIn("Recomputing", result.stdout)
            self.assertEqual("RELEASE_APP_CLIENT_ID" in result.stderr, reason.startswith("GH"))

    def test_releases_bump_independently_and_consume_fragments_once(self):
        cs_major = int(self.release("version", "csharp").split(".")[0])
        cpp_major, cpp_minor, _ = map(int, self.release("version", "cpp").split("."))
        summary = 'Preserve <T> & "values", $(BuildProperty), and %24.'
        self.write("changelog.d/1.csharp.patch.md", summary + "\n")
        self.write("changelog.d/2.csharp.major.md", "Change the resizing API.\n")
        self.write("changelog.d/2.cpp.minor.md", "Add an option for C++.\n")
        self.commit()

        self.release("preview", "csharp")
        self.assertEqual(self.release("version", "csharp"), f"{cs_major + 1}.0.0")
        notes = self.release("notes", "csharp")
        self.assertEqual(notes, f"- **Breaking**: Change the resizing API.\n- {summary}")
        self.assertIn("%24%28BuildProperty%29", self.read(MANIFESTS[0]))
        self.assertEqual(
            self.git("ls-files", "changelog.d").splitlines(),
            [
                "changelog.d/2.cpp.minor.md",
                "changelog.d/README.md",
            ],
        )
        self.release("preview", "cpp")
        self.assertEqual(self.release("version", "cpp"), f"{cpp_major}.{cpp_minor + 1}.0")
        self.commit()

        self.write("changelog.d/3.csharp.patch.md", "Fix a new regression.\n")
        self.commit()
        self.release("preview", "csharp")
        self.assertEqual(self.release("version", "csharp"), f"{cs_major + 1}.0.1")
        history = self.read("CHANGELOG.md")
        for summary in ("Change the resizing API.", "Add an option for C++.", "Fix a new regression."):
            self.assertEqual(history.count(summary), 1)
        self.assertIn(f"<!-- releases -->\n\n## C# {cs_major + 1}.0.1", history)
        self.assertIn(f"Fix a new regression.\n\n## C++ {cpp_major}.{cpp_minor + 1}.0", history)
        self.release("preview", "csharp")
        self.assertEqual(self.read("CHANGELOG.md"), history)

    def test_prepare_retries_the_saved_commit_and_leaves_new_fragments_queued(self):
        self.write("changelog.d/1.cpp.patch.md", "The first release.\n")
        self.commit()
        self.add_origin()
        gh = self.working / "gh"
        gh.write_text(
            "#!/bin/sh\n"
            'case "$TEST_RELEASE_STATUS" in\n'
            '  published) printf \'HTTP/2.0 200 OK\\n\\n{"tag_name":"%s","draft":false}\\n\' "${3##*/}" ;;\n'
            '  wrong) printf \'HTTP/2.0 200 OK\\n\\n{"tag_name":"other","draft":false}\\n\' ;;\n'
            '  string) printf \'HTTP/2.0 200 OK\\n\\n{"tag_name":"%s","draft":"false"}\\n\' "${3##*/}" ;;\n'
            '  missing) printf "HTTP/2.0 404 Not Found\\n"; exit 1 ;;\n'
            '  malformed) printf "HTTP/2.0 200 OK\\n\\nnull\\n" ;;\n'
            '  denied) printf "HTTP/2.0 403 Forbidden\\n"; exit 1 ;;\n'
            "  *) exit 2 ;;\n"
            "esac\n",
            encoding="utf-8",
        )
        gh.chmod(0o755)
        output = self.working / "output"
        env = dict(
            os.environ,
            GITHUB_OUTPUT=str(output),
            GITHUB_REPOSITORY="test/Memory",
            PATH=f"{self.working}{os.pathsep}{os.environ['PATH']}",
            TEST_RELEASE_STATUS="missing",
        )
        self.assertEqual(self.release("plan", "cpp", env=env), "needed=true")
        self.assertEqual(self.git("rev-parse", "HEAD"), self.git("rev-parse", "origin/main"))
        self.assertEqual(self.git("status", "--porcelain"), "")
        self.release("prepare", "cpp", env=env)
        self.assertEqual(self.release("plan", "cpp", env=env), "needed=true")
        self.assertEqual(self.release("plan", "cpp", env=dict(env, TEST_RELEASE_STATUS="published")), "needed=false")
        saved = self.git("rev-parse", "HEAD")
        self.assertEqual(output.read_text(), f"ref={saved}\nwaiting=false\n")
        self.assertEqual(self.git("rev-parse", "origin/main"), saved)

        self.git("checkout", "-B", "main", saved)
        self.write("changelog.d/2.cpp.patch.md", "A second release is queued.\n")
        newer = self.commit()
        self.git("push", "origin", "main")
        output.unlink()
        self.release("prepare", "cpp", env=dict(env, INCOMPLETE_RELEASE_APP="true"))
        self.assertEqual(output.read_text(), f"ref={saved}\nwaiting=true\n")
        self.assertEqual(self.git("rev-parse", "origin/main"), newer)
        self.assertTrue((self.repo / "changelog.d/2.cpp.patch.md").is_file())

        output.unlink()
        for status in ("denied", "malformed", "string", "wrong"):
            with self.subTest(status=status):
                result = self.run_command(
                    (sys.executable, RELEASE, "prepare", "cpp"), env=dict(env, TEST_RELEASE_STATUS=status)
                )
                self.assertNotEqual(result.returncode, 0)
                self.assertFalse(output.exists())
        self.release("prepare", "cpp", env=dict(env, TEST_RELEASE_STATUS="published"))
        new_release = self.git("rev-parse", "HEAD")
        self.assertNotEqual(new_release, newer)
        self.assertEqual(output.read_text(), f"ref={new_release}\nwaiting=false\n")
        self.assertEqual(self.release("notes", "cpp"), "- A second release is queued.")
        self.assertEqual(self.read("CHANGELOG.md").count("The first release."), 1)
        output.unlink()
        self.release("prepare", "cpp", env=dict(env, TEST_RELEASE_STATUS="published"))
        self.assertEqual(output.read_text(), "ref=\nwaiting=false\n")

    def test_partial_app_and_missing_nuget_are_reported_together_before_staging(self):
        for target in ("csharp", "cpp"):
            self.write(f"changelog.d/restricted.{target}.patch.md", "A patch.")
        original = self.commit()
        self.add_origin()
        env = dict(
            os.environ, GITHUB_OUTPUT=str(self.working / "output"), INCOMPLETE_RELEASE_APP="true", MISSING_NUGET="true"
        )
        for target in ("csharp", "cpp"):
            with self.subTest(target=target):
                result = self.run_command((sys.executable, RELEASE, "prepare", target), env=env)
                self.assertNotEqual(result.returncode, 0)
                for setting in ("RELEASE_APP_CLIENT_ID", "RELEASE_APP_PRIVATE_KEY", "NUGET_USER", "NUGET_TOKEN"):
                    self.assertIn(setting, result.stderr)
                self.assertEqual(self.git("rev-parse", "HEAD"), original)
                self.assertEqual(self.git("status", "--porcelain"), "")
                self.assertFalse(Path(env["GITHUB_OUTPUT"]).exists())

    def test_branch_protection_alone_does_not_prove_a_push_will_fail(self):
        # A protected ref can permit pushes, e.g. when only deletion is restricted.
        self.write("changelog.d/1.cpp.patch.md", "A patch.")
        self.commit()
        self.add_origin()
        output = self.working / "output"
        env = dict(os.environ, GITHUB_OUTPUT=str(output), GITHUB_REF_PROTECTED="true")
        self.release("prepare", "cpp", env=env)
        self.assertEqual(output.read_text(), f"ref={self.git('rev-parse', 'origin/main')}\nwaiting=false\n")
        workflow = (ROOT / ".github/workflows/prepare-release.yml").read_text()
        self.assertNotIn("github.ref_protected", workflow)

    def test_no_release_needs_no_credentials(self):
        self.add_origin()
        env = dict(
            os.environ, GITHUB_OUTPUT=str(self.working / "output"), INCOMPLETE_RELEASE_APP="true", MISSING_NUGET="true"
        )
        self.assertEqual(self.release("plan", "cpp", env=env), "needed=false")
        self.release("prepare", "cpp", env=env)
        self.assertEqual(Path(env["GITHUB_OUTPUT"]).read_text(), "ref=\nwaiting=false\n")

    def test_protected_main_reports_the_release_app_setup_and_retry_steps(self):
        for target in ("csharp", "cpp"):
            self.write(f"changelog.d/restricted.{target}.patch.md", "A release needing write access.\n")
        original = self.commit()
        self.add_origin()
        hook = self.working / "remote.git/hooks/pre-receive"
        hook.write_text(
            '#!/bin/sh\necho "Protected branch update failed for refs/heads/main" >&2\nexit 1\n', encoding="utf-8"
        )
        hook.chmod(0o755)
        output = self.working / "output"
        for target in ("csharp", "cpp"):
            with self.subTest(target=target):
                result = self.run_command(
                    (sys.executable, RELEASE, "prepare", target), env=dict(os.environ, GITHUB_OUTPUT=str(output))
                )
                self.assertNotEqual(result.returncode, 0)
                self.assertFalse(output.exists())
                self.assertEqual(self.git("rev-parse", "origin/main"), original)
                for instruction in (
                    "Contents: Read and write",
                    "allow it to push to main",
                    "RELEASE_APP_CLIENT_ID",
                    "RELEASE_APP_PRIVATE_KEY",
                    "rerun the release workflow",
                ):
                    self.assertIn(instruction, result.stderr)

    def test_github_release_resumes_an_incomplete_draft_with_the_saved_assets(self):
        self.add_origin()
        ref = self.git("rev-parse", "HEAD")
        version = self.release("version", "cpp")
        (self.repo / "scripts").mkdir()
        shutil.copyfile(RELEASE, self.repo / "scripts/release.py")
        gh = self.working / "gh"
        gh.write_text(
            "#!/bin/sh\n"
            'printf "%s\\n" "$*" >> "$RUNNER_TEMP/gh.log"\n'
            'if [ "$2" = view ] && [ -n "$LOOKUP_ERROR" ]; then echo "$LOOKUP_ERROR" >&2; exit 1; fi\n'
            'case "$2" in\n'
            '  view) echo "$TEST_RELEASE" ;;\n'
            "  upload|edit|create) exit 0 ;;\n"
            "  *) exit 2 ;;\n"
            "esac\n",
            encoding="utf-8",
        )
        gh.chmod(0o755)
        assets = [self.working / f"platform.memory_{version}.{suffix}" for suffix in ("zip", "conan.tgz")]
        for asset in assets:
            asset.touch()
        # Use the same Python executable that runs this experiment.
        (self.working / "python3").symlink_to(sys.executable)
        receipt = {"isDraft": True, "targetCommitish": ref, "tagName": f"cpp_{version}"}
        env = dict(
            os.environ,
            GITHUB_REPOSITORY="test/Memory",
            RUNNER_TEMP=str(self.working),
            PATH=f"{self.working}{os.pathsep}{os.environ['PATH']}",
            TEST_RELEASE=json.dumps(receipt),
        )
        command = ("bash", ROOT / "scripts/publish-github-release.sh", "cpp", version, ref, *assets)
        self.run_command(command, env=env, check=True)
        calls = (self.working / "gh.log").read_text().splitlines()
        self.assertEqual([call.split()[1] for call in calls], ["view", "upload", "edit"])
        self.assertTrue(all(str(asset) in calls[1] for asset in assets))
        self.assertIn("--draft=false", calls[2])

        (self.working / "gh.log").unlink()
        different = dict(receipt, targetCommitish="different-commit")
        failure = self.run_command(command, env=dict(env, TEST_RELEASE=json.dumps(different)))
        self.assertNotEqual(failure.returncode, 0)
        self.assertIn("draft targets different-commit", failure.stdout)
        self.assertEqual(len((self.working / "gh.log").read_text().splitlines()), 1)

        for fields, valid in (
            ({"isDraft": "false"}, False),
            ({"isDraft": False, "tagName": "wrong"}, False),
            ({"isDraft": False}, True),
        ):
            with self.subTest(fields=fields):
                (self.working / "gh.log").unlink()
                result = self.run_command(command, env=dict(env, TEST_RELEASE=json.dumps(receipt | fields)))
                self.assertEqual(result.returncode == 0, valid)
                self.assertEqual(len((self.working / "gh.log").read_text().splitlines()), 1)

        for reason, expected in (("HTTP 403", ["view"]), ("release not found", ["view", "create"])):
            (self.working / "gh.log").unlink()
            result = self.run_command(command, env=dict(env, LOOKUP_ERROR=reason))
            self.assertEqual(result.returncode == 0, "create" in expected)
            calls = (self.working / "gh.log").read_text().splitlines()
            self.assertEqual([call.split()[1] for call in calls], expected)


if __name__ == "__main__":
    unittest.main()
