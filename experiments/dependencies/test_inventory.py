"""Offline regression checks for the dependency report."""

import unittest
from unittest.mock import patch

import inventory


class InventoryTests(unittest.TestCase):
    def test_action_and_bundle_share_a_release_feed(self):
        tags = ["codeql-bundle-v2.27.7", "v3.39.7", "v4.9.9", "v4.39.7", "v4.40.0-rc.1"]
        self.assertEqual(inventory.newest_action([{"tagName": tag} for tag in tags]), "v4.39.7")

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
