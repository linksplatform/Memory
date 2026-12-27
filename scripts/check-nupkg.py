"""Check the package identity and archive integrity without extracting files."""

import sys
from xml.etree import ElementTree
from zipfile import BadZipFile, ZipFile


def check(path, package, version):
    with ZipFile(path) as archive:
        manifests = [item for item in archive.infolist() if item.filename.lower().endswith(".nuspec")]
        if len(manifests) != 1 or "/" in manifests[0].filename:
            raise ValueError("expected one root package manifest")
        if archive.testzip() is not None:
            raise ValueError("package failed its CRC check")
        root = ElementTree.fromstring(archive.read(manifests[0]))
        name = root.findtext("{*}metadata/{*}id", "")
        actual = root.findtext("{*}metadata/{*}version", "")
        if name.lower() != package.lower() or actual != version:
            raise ValueError(f"expected {package} {version}")


if __name__ == "__main__":
    try:
        check(*sys.argv[1:])
    except (BadZipFile, ElementTree.ParseError, ValueError) as error:
        sys.exit(f"::error::Invalid NuGet package: {error}")
