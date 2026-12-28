"""Check the package identity and archive integrity without extracting files."""

import sys
from pathlib import Path
from xml.etree import ElementTree  # nosec B405 - only bounded UTF-8 without DTDs below
from zipfile import BadZipFile, ZipFile


def check(path, package, version):
    if Path(path).stat().st_size > 250_000_000:
        raise ValueError("package exceeds the NuGet.org 250 MB limit")
    with ZipFile(path) as archive:
        manifests = [item for item in archive.infolist() if item.filename.lower().endswith(".nuspec")]
        if len(manifests) != 1 or "/" in manifests[0].filename or "\\" in manifests[0].filename:
            raise ValueError("expected one root package manifest")
        if manifests[0].file_size > 1024 * 1024:
            raise ValueError("package manifest exceeds 1 MiB")
        if archive.testzip() is not None:
            raise ValueError("package failed its CRC check")
        # Both packers produce UTF-8. Decode first so an encoding switch cannot hide declarations.
        xml = archive.read(manifests[0]).decode("utf-8-sig")
        if "<!DOCTYPE" in xml or "\0" in xml:
            raise ValueError("unsafe package manifest")
        root = ElementTree.fromstring(xml)  # nosec B314 - no DTD or entity definitions
        if root.tag.split("}")[-1] != "package" or len(root.findall("{*}metadata")) != 1:
            raise ValueError("expected one package metadata element")
        for field in ("id", "version"):
            if len(root.findall(f"{{*}}metadata/{{*}}{field}")) != 1:
                raise ValueError(f"expected one package {field}")
        name = root.findtext("{*}metadata/{*}id", "")
        actual = root.findtext("{*}metadata/{*}version", "")
        if name.lower() != package.lower() or actual != version:
            raise ValueError(f"expected {package} {version}")


if __name__ == "__main__":
    try:
        check(*sys.argv[1:])
    except (BadZipFile, ElementTree.ParseError, ValueError) as error:
        sys.exit(f"::error::Invalid NuGet package: {error}")
