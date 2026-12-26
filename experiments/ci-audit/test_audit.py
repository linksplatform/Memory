"""Coverage and verdict regression tests for the Conan audit."""

import runpy
import unittest
from pathlib import Path

audit = runpy.run_path(Path(__file__).resolve().parents[2] / "scripts/audit-conan.py")


class AuditTests(unittest.TestCase):
    def test_malformed_and_partial_reports_never_pass(self):
        clean = {"vulnerabilities": {"totalCount": 0, "edges": []}}
        data = {"lib/1": clean}
        for report in (
            {"data": data, "error": "incomplete"},
            {"data": data, "conan_error": "Authentication error (403)."},
            {"data": {"lib/1": {"vulnerabilities": {"totalCount": False, "edges": []}}}},
            {"data": {"lib/1": None}},
            {"data": None},
        ):
            with self.subTest(report=report), self.assertRaises((ValueError, TypeError)):
                audit["validate"](["lib/1"], report)

    def test_build_and_runtime_dependencies(self):
        lock = {"requires": ["a/1#rev"], "build_requires": ["b/2#rev", "a/1#rev"]}
        refs = audit["components"](lock)
        self.assertEqual(refs, ["a/1", "b/2"])
        clean = {"vulnerabilities": {"totalCount": 0, "edges": []}}
        data = {"a/1": clean, "b/2": clean}
        audit["validate"](refs, {"data": data})
        for result in ({"error": "unknown"}, {}, {"vulnerabilities": {"totalCount": 1, "edges": [{}]}}):
            with self.assertRaises(ValueError):
                audit["validate"](refs, {"data": {**data, "b/2": result}})
        with self.assertRaises(ValueError):
            audit["validate"](refs, {"data": {"a/1": clean}})


if __name__ == "__main__":
    unittest.main()
