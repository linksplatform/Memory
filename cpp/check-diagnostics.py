"""Classify known CI diagnostics and fail if the tool reports a new warning."""

import re
import sys

DEPRECATED = "WARN: deprecated: Usage of deprecated Conan 1.X features that will be removed in Conan 2.X:"
GSL = "    'cpp_info.names' used in: ms-gsl/5.0.1"
NAME = "WARN: Name containing special chars is discouraged 'platform.memory'"


def check(lines, bounded=False):
    lines = iter(lines)
    expected_failures = 0
    failed = False
    for line in lines:
        message = line.rstrip()
        if bounded and re.fullmatch(r"==\d+==WARNING: AddressSanitizer failed to allocate 0x8000000 bytes", message):
            expected_failures += 1
            print("Expected ASan rejection of 128 MiB under the 64 MiB limit.")
        elif not bounded and message == NAME:
            print("Keeping the published Conan reference platform.memory for existing consumers.")
        elif not bounded and message == DEPRECATED:
            detail = next(lines, "").rstrip()
            if detail == GSL:
                print("ms-gsl/5.0.1 sets cpp_info.names, a no-op in Conan 2 (conan-center-index#31362).")
            else:
                print(message, detail, sep="\n")
                failed = True
        else:
            print(message)
            if re.search(r"\bWARN(?:ING)?:", message, re.IGNORECASE):
                failed = True
    if bounded and expected_failures != 1:
        raise ValueError(f"Expected one bounded allocation failure, saw {expected_failures}")
    if failed:
        raise ValueError("Unexpected diagnostic above")


if __name__ == "__main__":
    check(sys.stdin, bounded=sys.argv[1:] == ["--bounded"])
