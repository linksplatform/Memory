"""Check the staged Pages root and the guides shipped on NuGet without network access."""

import re
import sys
from pathlib import Path
from urllib.parse import urldefrag

ROOT = Path(__file__).resolve().parents[2]
SITE = Path(sys.argv[1]).resolve()
PAGES = "https://linksplatform.github.io/Memory/"
REPO = "https://github.com/linksplatform/Memory/"
GUIDES = [ROOT / lang / "README.md" for lang in ("cpp", "csharp")]


def check(source, link):
    path, anchor = urldefrag(link)
    if path.startswith(PAGES):
        target = SITE / path.removeprefix(PAGES)
    elif path.startswith((REPO + "blob/main/", REPO + "tree/main/")):
        target = ROOT / path.split("/main/", 1)[1]
    elif path.startswith(REPO + "actions/workflows/"):
        target = ROOT / ".github/workflows" / path.split("/workflows/")[1].removesuffix("/badge.svg")
    elif path.startswith("https://"):
        return
    elif path and source in GUIDES:
        raise ValueError(f"{source}: link outside the NuGet README: {link}")
    else:
        target = source.parent / path if path else source

    # The PDF is built separately and retained between source changes.
    if target == SITE / "csharp/Platform.Memory.pdf":
        return
    if target.is_dir() and target.is_relative_to(SITE):
        target /= "index.html"
    if not target.exists():
        raise ValueError(f"{source}: missing target for {link}")
    if anchor and anchor != "readme":
        headings = re.findall(r"^#+ (.+)$", target.read_text(), re.MULTILINE)
        if anchor not in {heading.lower().replace(" ", "-") for heading in headings}:
            raise ValueError(f"{source}: missing heading for {link}")


home = SITE / "index.html"
links = re.findall(r'href="([^"]+)"', home.read_text())
for required in (
    "csharp/",
    "csharp/api/Platform.Memory.html",
    REPO + "blob/main/cpp/README.md",
    "cpp/files.html",
    "rust/platform_mem/",
    "https://docs.rs/platform-mem/",
):
    if required not in links:
        raise ValueError(f"Documentation home missing {required}")
for link in links:
    check(home, link)
for guide in [ROOT / "README.md", *GUIDES, *ROOT.glob("examples/*/README.md")]:
    markdown = re.sub(r"```.*?```", "", guide.read_text(), flags=re.DOTALL)
    for link in re.findall(r"\]\(([^)]+)\)|^\[[^]]+\]: (\S+)", markdown, re.MULTILINE):
        check(guide, link[0] or link[1])

# Doxygen can succeed with an incomplete INPUT or FILE_PATTERNS selection.
files = (SITE / "cpp/files.html").read_text()
for header in (ROOT / "cpp/Platform.Memory").rglob("*.h"):
    entry = re.search(rf'>{re.escape(header.name)}</a></td><td class="desc">(.+?)</td>', files)
    if not entry or not entry[1].strip():
        raise ValueError(f"Missing Doxygen reference for {header}")
