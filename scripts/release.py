#!/usr/bin/env python3
"""Check changelog fragments and prepare C# and C++ package releases."""

import argparse
import json
import os
import re
import subprocess  # nosec B404 - Git and gh run directly without a shell.
import sys
from datetime import UTC, datetime
from html import escape, unescape
from pathlib import Path

PACKAGES = {
    "csharp": ("C#", "csharp/Platform.Memory/Platform.Memory.csproj", "VersionPrefix", "PackageReleaseNotes"),
    "cpp": ("C++", "cpp/Platform.Memory/Platform.Memory.TemplateLibrary.nuspec", "version", "releaseNotes"),
}
FRAGMENT = re.compile(r"[A-Za-z0-9][A-Za-z0-9_-]*\.(csharp|cpp)\.(major|minor|patch)\.md")
BUMP_ORDER = {"major": 0, "minor": 1, "patch": 2}
FRAGMENTS = Path("changelog.d")
FRAGMENT_GUIDE = FRAGMENTS / "README.md"
CHANGELOG = Path("CHANGELOG.md")
INSERT = "<!-- releases -->\n\n"
MSBUILD_ESCAPES = str.maketrans({char: f"%{ord(char):02X}" for char in "%$@();?*'"})


def git(*args):
    return subprocess.check_output(("git", *args), text=True)  # nosec B603


def paths(output):
    return [Path(name) for name in output.split("\0") if name]


def fragment(path):
    match = FRAGMENT.fullmatch(path.name)
    if path.parent != FRAGMENTS or not match:
        raise ValueError(f"{path}: expected <id>.<csharp|cpp>.<major|minor|patch>.md")
    if path.is_symlink() or not path.is_file():
        raise ValueError(f"{path}: expected a regular file")
    summary = " ".join(path.read_text(encoding="utf-8").split())
    if not summary or any(ord(char) < 32 for char in summary):
        raise ValueError(f"{path}: write a non-empty changelog entry")
    target, bump = match.groups()
    return target, BUMP_ORDER[bump], summary


def check(base, head):
    diff = ("diff", "--name-only", "--no-renames", "-z")
    base = git("rev-parse", "--verify", "--end-of-options", f"{base}^{{commit}}").strip()
    head = git("rev-parse", "--verify", "--end-of-options", f"{head}^{{commit}}").strip()
    changed = paths(git(*diff, base, head, "--"))
    added = set(paths(git(*diff, "--diff-filter=A", base, head, "--", str(FRAGMENTS))))
    supplied = set()
    for path in paths(git(*diff, "--diff-filter=AMT", base, head, "--", str(FRAGMENTS))):
        if path != FRAGMENT_GUIDE:
            target, _, _ = fragment(path)
            if path in added:
                supplied.add(target)

    for target, (_, manifest, _, _) in PACKAGES.items():
        if Path(manifest) in changed and metadata(target, base)[0] != metadata(target, head)[0]:
            raise ValueError(f"{manifest}: request the version bump with a changelog fragment instead")

    required = set()
    for path in changed:
        name = path.as_posix()
        if name.startswith("csharp/Platform.Memory/") or name in {
            "csharp/README.md",
            "csharp/Directory.Build.props",
            "LICENSE",
        }:
            required.add("csharp")
        if name.startswith("cpp/Platform.Memory/") or name in {
            "cpp/README.md",
            "cpp/package-conan.sh",
            "cpp/platform.memory-release.patch",
            "LICENSE",
        }:
            required.add("cpp")
    if required - supplied:
        raise ValueError(
            f"Add a changelog fragment for {', '.join(sorted(required - supplied))} in this PR. See {FRAGMENT_GUIDE}."
        )
    print("Changelog fragments checked.")


def pending_fragments(target):
    result = []
    for path in paths(git("ls-files", "-z", "--", str(FRAGMENTS))):
        if path == FRAGMENT_GUIDE:
            continue
        scope, bump, summary = fragment(path)
        if scope == target:
            result.append((bump, path, summary))
    return sorted(result)


def manifest_element(tag):
    return re.compile(rf"(?<=<{tag}>).*?(?=</{tag}>)", flags=re.DOTALL)


def metadata(target, ref=None):
    _, manifest, version_tag, notes_tag = PACKAGES[target]
    source = git("show", f"{ref}:{manifest}") if ref else Path(manifest).read_text(encoding="utf-8")
    versions = manifest_element(version_tag).findall(source)
    release_notes = manifest_element(notes_tag).findall(source)
    if len(versions) != 1 or len(release_notes) != 1:
        raise ValueError(f"{manifest}: expected one {version_tag} and one {notes_tag} element")
    version, notes = unescape(versions[0]), unescape(release_notes[0])
    if target == "csharp":
        notes = re.sub(r"%([\da-fA-F]{2})", lambda match: chr(int(match[1], 16)), notes)
    if not re.fullmatch(r"(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)", version):
        raise ValueError(f"{manifest}: expected a stable major.minor.patch version")
    return version, notes


def stage(target, fragments):
    title, manifest, version_tag, notes_tag = PACKAGES[target]
    version, _ = metadata(target)
    parts = [int(part) for part in version.split(".")]
    bump = fragments[0][0]
    parts[bump] += 1
    parts[bump + 1 :] = [0] * (2 - bump)
    version = ".".join(map(str, parts))
    notes = "\n".join(f"- {'**Breaking**: ' if kind == 0 else ''}{summary}" for kind, _, summary in fragments)

    history = CHANGELOG.read_text(encoding="utf-8")
    if history.count(INSERT) != 1:
        raise ValueError(f"{CHANGELOG}: expected one release insertion marker")
    date = datetime.now(UTC).date().isoformat()
    section = f"## {title} {version} ({date})\n\n{notes}\n\n"
    manifest_path = Path(manifest)
    source = manifest_path.read_text(encoding="utf-8")
    package_notes = notes.translate(MSBUILD_ESCAPES) if target == "csharp" else notes
    for tag, value in ((version_tag, version), (notes_tag, package_notes)):
        source, count = manifest_element(tag).subn(lambda _, value=value: escape(value, quote=False), source)
        if count != 1:
            raise ValueError(f"{manifest}: expected one {tag} element")
    manifest_path.write_text(source, encoding="utf-8")
    CHANGELOG.write_text(history.replace(INSERT, INSERT + section), encoding="utf-8")
    git("rm", "--", *(str(path) for _, path, _ in fragments))
    git("add", "--", str(CHANGELOG), manifest)
    return version


def published(target, version):
    repo = os.environ["GITHUB_REPOSITORY"]
    tag = f"{target}_{version}"
    result = subprocess.run(  # nosec B603
        ("gh", "api", "--include", f"repos/{repo}/releases/tags/{tag}"),
        capture_output=True,
        text=True,
        check=False,
    )
    if result.returncode == 0:
        release = json.loads(result.stdout.partition("\n\n")[2])
        if (
            not isinstance(release, dict)
            or release.get("tag_name") != tag
            or not isinstance(release.get("draft"), bool)
        ):
            raise ValueError(f"Invalid release data for {tag}. Check the GitHub release before retrying.")
        return not release["draft"]
    if not re.match(r"HTTP/\S+ 404(?:\s|$)", result.stdout):
        raise ValueError(result.stderr.strip() or f"Could not check the {target}_{version} GitHub release")
    return False


def check_credentials():
    # The caller passes only presence checks. A saved release needs no new push.
    errors = []
    if os.getenv("INCOMPLETE_RELEASE_APP") == "true":
        errors.append("Set both RELEASE_APP_CLIENT_ID and RELEASE_APP_PRIVATE_KEY or leave both unset.")
    if os.getenv("MISSING_NUGET") == "true":
        errors.append("Configure Trusted Publishing with NUGET_USER or set a package-scoped NUGET_TOKEN.")
    if errors:
        raise ValueError(" ".join(errors) + " Then rerun the release workflow on main. See changelog.d/README.md.")


def unpublished(target):
    previous = git("log", "-1", "--first-parent", "--format=%H", "--grep", f"^Memory-Release: {target}/[0-9]").strip()
    if previous and not published(target, metadata(target, previous)[0]):
        return previous
    return None


def plan(target):
    # Read only. Re-evaluate after acquiring the shared writer queue in prepare().
    if unpublished(target):
        return True
    if pending_fragments(target):
        check_credentials()
        return True
    return False


def prepare(target):
    for attempt in range(1, 5):
        git("fetch", "origin", "main")
        git("checkout", "--detach", "FETCH_HEAD")
        current = git("rev-parse", "HEAD").strip()
        fragments = pending_fragments(target)
        if os.getenv("CI_VERBOSE") == "true":
            print(f"Preparing {target} at {current}, attempt {attempt}/4, {len(fragments)} queued fragments.")
        previous = unpublished(target)
        if previous:
            # Retry a failed release from its original commit and keep newer fragments queued.
            print(f"Retrying the unpublished {target} release at {previous}.")
            return previous, bool(fragments)
        if not fragments:
            print(f"No pending {target} release or changelog fragments.")
            return "", False
        check_credentials()
        version = stage(target, fragments)
        expected = {CHANGELOG, Path(PACKAGES[target][1]), *(path for _, path, _ in fragments)}
        staged = set(paths(git("diff", "--cached", "--no-renames", "--name-only", "-z", current)))
        if staged != expected:
            raise ValueError("Refusing to commit unexpected release files: " + str(staged ^ expected))
        git(
            "-c",
            "user.name=github-actions[bot]",
            "-c",
            "user.email=41898282+github-actions[bot]@users.noreply.github.com",
            "commit",
            "-m",
            f"Release {PACKAGES[target][0]} {version}",
            "-m",
            f"Memory-Release: {target}/{version}",
        )
        release_ref = git("rev-parse", "HEAD").strip()
        push = subprocess.run(  # nosec B603
            ("git", "push", "origin", "HEAD:refs/heads/main"),
            capture_output=True,
            text=True,
            check=False,
        )
        if push.returncode == 0:
            return release_ref, False
        diagnostic = push.stdout + push.stderr
        if re.search(r"GH006|GH013|protected branch|repository rule", diagnostic, re.IGNORECASE):
            print(diagnostic, file=sys.stderr)
            raise ValueError(
                "Release denied by branch protection. Install a release GitHub App "
                "with Contents: Read and write, allow it to push to main in branch protection "
                "and applicable rulesets, set RELEASE_APP_CLIENT_ID and RELEASE_APP_PRIVATE_KEY, "
                "then rerun the release workflow on main. See changelog.d/README.md."
            )
        if not re.search(r"non-fast-forward|\(fetch first\)", diagnostic, re.IGNORECASE):
            raise ValueError(f"Could not push the release commit to main: {diagnostic}")
        print(f"Main advanced during attempt {attempt}/4. Recomputing the release from the new tip.")
    raise ValueError("Main kept advancing while preparing the release. Rerun the release workflow.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    check_parser = commands.add_parser("check")
    check_parser.add_argument("base")
    check_parser.add_argument("head")
    for command in ("preview", "plan", "prepare", "version", "notes"):
        commands.add_parser(command).add_argument("target", choices=PACKAGES)
    args = parser.parse_args()
    try:
        if args.command == "check":
            check(args.base, args.head)
        elif args.command == "preview":
            fragments = pending_fragments(args.target)
            if fragments:
                print(f"Previewing {args.target} {stage(args.target, fragments)}")
        elif args.command == "plan":
            print(f"needed={str(plan(args.target)).lower()}")
        elif args.command == "prepare":
            ref, waiting = prepare(args.target)
            with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
                output.write(f"ref={ref}\nwaiting={str(waiting).lower()}\n")
        else:
            version, notes = metadata(args.target)
            print(version if args.command == "version" else notes)
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        prefix = "::error::" if os.environ.get("GITHUB_ACTIONS") else ""
        sys.exit(f"{prefix}Release automation: {error}")


if __name__ == "__main__":
    main()
