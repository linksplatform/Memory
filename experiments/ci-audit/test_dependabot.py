"""Replay paginated Dependabot health responses without GitHub credentials."""

import json
import runpy
import unittest
from datetime import UTC, datetime
from pathlib import Path
from unittest.mock import patch

monitor = runpy.run_path(Path(__file__).resolve().parents[2] / "scripts/check-dependabot.py")
now = datetime(2026, 12, 20, tzinfo=UTC)
bot = {"login": "dependabot[bot]"}
pull = {"number": 10, "state": "open", "user": bot, "body": "", "created_at": "2026-12-06T00:00:00Z"}
banner = "Dependabot is rebasing this PR\n"


class HealthTests(unittest.TestCase):
    def check(self, pages, comments=None):
        responses = [json.dumps(pages), json.dumps(comments if comments is not None else [[]])]
        with patch("subprocess.check_output", side_effect=responses):
            return monitor["stalled"]("owner/repo", now)

    def test_incomplete_pages_never_mean_healthy(self):
        for pages in (
            [],
            [None],
            [[pull], [{}]],
            [[dict(pull, number=True)]],
            [[dict(pull, state="unknown")]],
            [[{"state": "open"}]],
        ):
            with self.subTest(pages=pages), self.assertRaises(ValueError):
                self.check(pages)
        with self.assertRaises(ValueError):
            self.check([[pull]], [])

    def test_thresholds_and_author(self):
        self.assertEqual(self.check([[]]), [])
        self.assertEqual(self.check([[dict(pull, user=None)]]), [])
        self.assertEqual(self.check([[dict(pull, body=banner * 2)]]), [])
        self.assertEqual(self.check([[pull]], [[{"user": {"login": "reader"}, "body": banner * 3}]]), [])
        self.assertEqual(self.check([[], [dict(pull, body=banner * 3)]]), [(10, 14, 3)])
        self.assertEqual(self.check([[pull]], [[], [{"user": bot, "body": banner * 3}]]), [(10, 14, 3)])
        self.assertEqual(self.check([[dict(pull, created_at="2026-12-05T00:00:00Z")]]), [(10, 15, 0)])


if __name__ == "__main__":
    unittest.main()
