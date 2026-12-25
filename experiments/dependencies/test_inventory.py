"""Offline regression checks for the dependency report."""

import unittest
from pathlib import Path
from unittest.mock import patch

import inventory
import yaml


class InventoryTests(unittest.TestCase):
    def test_action_and_bundle_share_a_release_feed(self):
        tags = ["codeql-bundle-v2.27.7", "v3.39.7", "v4.9.9", "v4.39.7", "v4.40.0-rc.1"]
        releases = [{"tag_name": tag, "prerelease": False, "draft": False} for tag in tags]
        releases.append({"tag_name": "v4.40.0", "prerelease": True, "draft": False})
        releases.append({"tag_name": "v5.0.0", "prerelease": False, "draft": True})
        self.assertEqual(inventory.newest_action(releases), "v4.39.7")

    def test_linux_compiler_lock(self):
        with patch("inventory.get", return_value=b""), patch("inventory.ZipFile"):
            pins = inventory.inventory(None)
        manifest = yaml.safe_load(Path(".github/actions/setup-cpp/environment.yml").read_text())
        for spec in manifest["dependencies"]:
            name, version = spec.split("=")
            self.assertEqual(pins["Conda", name], {version}, "Regenerate gcc-linux-64.lock after a compiler update")
        self.assertEqual(pins["Conda", "gxx_impl_linux-64"], pins["Conda", "gcc_impl_linux-64"])
        self.assertEqual(pins["Conda", "libstdcxx"], pins["Conda", "gxx_impl_linux-64"])
        self.assertNotIn("1.5.7", pins.get(("Conda", "zstd"), set()))

    def test_include_all_tracked_requirements_and_action_pins(self):
        with patch("inventory.get", return_value=b""), patch("inventory.ZipFile"):
            pins = inventory.inventory(None)
        for key in (
            ("PyPI", "ruff"),
            ("PyPI", "conan"),
            ("Actions", "rhysd/actionlint"),
            ("Actions", "github/codeql-action"),
        ):
            self.assertIn(key, pins)


if __name__ == "__main__":
    unittest.main()
