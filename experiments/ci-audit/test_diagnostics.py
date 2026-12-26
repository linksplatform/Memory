"""Exercise the real Conan and ASan diagnostics from issue 213."""

import contextlib
import io
import runpy
import unittest
from pathlib import Path

diagnostics = runpy.run_path(Path(__file__).resolve().parents[2] / "cpp/check-diagnostics.py")
check = diagnostics["check"]


class DiagnosticTests(unittest.TestCase):
    def test_conan(self):
        header, detail = diagnostics["DEPRECATED"], diagnostics["GSL"]
        check([header, detail, diagnostics["NAME"]])
        for lines in ([header], [header, detail.replace("5.0.1", "5.0.2")], ["other: WARN: deprecated"]):
            with self.assertRaises(ValueError), contextlib.redirect_stdout(io.StringIO()):
                check(lines)

    def test_bounded_only(self):
        failure = "==3283==WARNING: AddressSanitizer failed to allocate 0x8000000 bytes"
        check([failure], bounded=True)
        for lines in ([], [failure, failure], [failure, failure.replace("8000000", "8000")]):
            with self.assertRaises(ValueError), contextlib.redirect_stdout(io.StringIO()):
                check(lines, bounded=True)
        with self.assertRaises(ValueError), contextlib.redirect_stdout(io.StringIO()):
            check([failure])


if __name__ == "__main__":
    unittest.main()
