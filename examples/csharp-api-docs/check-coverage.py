"""Compare the compiler's documentation IDs with DocFX's rendered member headings."""

import re
import sys
from html import unescape
from pathlib import Path
from xml.etree import ElementTree

site = Path(sys.argv[1])
expected = set()
for filename in sys.argv[2:]:
    members = ElementTree.parse(filename).findall("members/member")
    if not members:
        sys.exit(f"No documented members in {filename}")
    expected.update(member.attrib["name"].split(":", 1)[1] for member in members)
if not expected:
    sys.exit("Pass the generated Platform.Memory.xml files after the site directory")

rendered = set()
for page in (site / "api").glob("Platform.Memory.*.html"):
    # Keep each summary and parameter check within its own heading.
    sections = re.split(r'<h[14] [^>]*data-uid="([^"]+)"[^>]*>', page.read_text(encoding="utf-8"))
    for uid, body in zip(sections[1::2], sections[2::2], strict=True):
        summary = re.search(r'<div class="markdown level[01] summary">(.*?)</div>', body, re.S)
        if not summary or not unescape(re.sub("<[^>]+>", "", summary[1])).strip():
            sys.exit(f"{page}: empty summary for {uid}")
        if uid.endswith(".DistributedDirectMemory`1.Item(System.Int64)") and (
            "The zero-based index of the initialized element." not in body
        ):
            sys.exit(f"{page}: missing index description for {uid}")
        rendered.add(unescape(uid))

missing = sorted(expected - rendered)
if missing:
    sys.exit("Missing DocFX headings:\n" + "\n".join(missing))
print(f"Verified {len(expected)} compiler documentation IDs and {len(rendered)} rendered summaries.")
