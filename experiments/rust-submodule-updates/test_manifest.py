"""Guard the CI-only manifest projection against changes upstream."""

import runpy
import tomllib
import unittest
from pathlib import Path

prepare = runpy.run_path(Path(__file__).resolve().parents[2] / "scripts/prepare-rust.py")["workspace_manifest"]


class WorkspaceTest(unittest.TestCase):
    def test_only_redundant_fields_are_removed(self):
        profile = "[profile.release]\nlto = true\n"
        package = '[package]\nrepository = "repo"\nhomepage = "repo"\n'
        root = tomllib.loads(profile)
        source = package + profile + '[dependencies]\nlibc = "0.2"\n'
        normalized = prepare(source, root)
        self.assertEqual(
            tomllib.loads(normalized), {"package": {"repository": "repo"}, "dependencies": {"libc": "0.2"}}
        )
        self.assertEqual(prepare(normalized, root), normalized)
        with self.assertRaises(ValueError):
            prepare(source, {})
        distinct = package.replace('homepage = "repo"', 'homepage = "docs"')
        self.assertEqual(prepare(distinct, root), distinct)


if __name__ == "__main__":
    unittest.main()
