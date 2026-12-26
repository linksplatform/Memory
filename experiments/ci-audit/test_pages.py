"""Replay the Pages race from Memory run 51853416549 without making API calls."""

import sys
import unittest
from pathlib import Path
from unittest.mock import call, patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "scripts"))
import pages

TIP = "d4bea1327fbff70e2548f94ff3fb600ab9c475c0"
BUILT = {"commit": TIP, "status": "built"}
ERROR = {"commit": TIP, "status": "errored"}
BUILDING = {"commit": TIP, "status": "building"}
STALE = {"commit": "e4c0646", "status": "built"}


@patch("pages.time.sleep")
class PagesTests(unittest.TestCase):
    def test_cancelled_duplicate_then_success(self, sleep):
        with patch("pages.api", side_effect=[STALE] + [ERROR] * 6 + [ConnectionError(), BUILDING, BUILT]) as api:
            pages.wait_for_build(TIP, pushed=True)
            self.assertEqual(api.call_args_list, [call("GET")] * 10)

    def test_existing_build_needs_no_post(self, sleep):
        with patch("pages.api", return_value=BUILT) as api:
            pages.wait_for_build(TIP, pushed=False)
            api.assert_called_once_with("GET")

    def test_request_once_when_push_did_not_trigger_or_rerunning_failure(self, sleep):
        for state in (STALE, ERROR):
            with patch("pages.api", side_effect=[state] * 4 + [None, state, BUILDING, BUILT]) as api:
                pages.wait_for_build(TIP, pushed=state == STALE)
                self.assertEqual(api.call_args_list.count(call("POST")), 1)

    def test_stale_success_and_persistent_errors_fail(self, sleep):
        for state in (STALE, ERROR, BUILDING):
            with patch("pages.api", return_value=state) as api, self.assertRaisesRegex(RuntimeError, TIP):
                pages.wait_for_build(TIP, pushed=True)
            self.assertLessEqual(api.call_count, 25)
            self.assertEqual(api.call_args_list.count(call("POST")), int(state == STALE))

    def test_read_retry_and_permanent_refusal(self, sleep):
        with patch.dict("os.environ", GITHUB_REPOSITORY="example/repo"):
            with patch("pages.subprocess.run", return_value=pages.subprocess.CompletedProcess([], 1, "", "HTTP 503")):
                with self.assertRaises(ConnectionError):
                    pages.api("GET")
                with self.assertRaises(RuntimeError):
                    pages.api("POST")
            with patch("pages.subprocess.run", return_value=pages.subprocess.CompletedProcess([], 1, "", "HTTP 403")):
                with self.assertRaisesRegex(RuntimeError, "403"):
                    pages.wait_for_build(TIP, pushed=True)
                sleep.assert_not_called()


if __name__ == "__main__":
    unittest.main()
