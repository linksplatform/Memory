"""A successful upload alone does not establish a successful analysis."""

import runpy
import unittest
from pathlib import Path

validate = runpy.run_path(Path(__file__).resolve().parents[2] / "scripts/check-sarif.py")["validate"]


class SarifTests(unittest.TestCase):
    def test_require_complete_analysis(self):
        invocation = {"executionSuccessful": True, "exitCode": 0}
        run = {"tool": {"driver": {"name": "CodeQL"}}, "invocations": [invocation], "results": []}
        report = {"version": "2.1.0", "runs": [run]}
        self.assertEqual(validate(report), [])
        for change in ({"results": [{"ruleId": "example"}]}, {"invocations": []}, {"tool": {}}):
            self.assertTrue(validate({**report, "runs": [run, {**run, **change}]}))
        for change in ({"exitCode": False}, {"exitCode": 1}, {"toolExecutionNotifications": [{"level": "warning"}]}):
            self.assertTrue(validate({**report, "runs": [{**run, "invocations": [{**invocation, **change}]}]}))


if __name__ == "__main__":
    unittest.main()
