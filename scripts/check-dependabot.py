"""Check stalled updates, following the Python and C++ template health monitors."""

import json
import os
import subprocess  # nosec B404 - fixed gh executable, no shell
import sys
from datetime import UTC, datetime, timedelta

BOT = "dependabot[bot]"
BANNER = "Dependabot is rebasing this PR"


def records(endpoint):
    command = ["gh", "api", "--paginate", "--slurp", endpoint]
    pages = json.loads(subprocess.check_output(command))  # nosec B603 - repository path and integer PR ID
    if not isinstance(pages, list) or not pages or any(not isinstance(page, list) for page in pages):
        raise ValueError("Expected paginated GitHub arrays")
    for page in pages:
        for row in page:
            if not isinstance(row, dict) or "user" not in row:
                raise ValueError("Missing GitHub record or author")
            user = row["user"]
            if user is None:  # GitHub preserves records after account deletion.
                continue
            if not isinstance(user, dict) or not isinstance(user.get("login"), str) or not user["login"]:
                raise ValueError("Invalid GitHub login")
            if user["login"] == BOT:
                yield row


def banners(row):
    body = row.get("body")
    if "body" not in row or (body is not None and not isinstance(body, str)):
        raise ValueError("Missing or invalid Dependabot body")
    return (body or "").count(BANNER)


def stalled(repository, now):
    api = f"repos/{repository}"
    failures = []
    for pull in records(f"{api}/pulls?state=open&per_page=100"):
        number = pull.get("number")
        if pull.get("state") != "open" or not isinstance(number, int) or isinstance(number, bool) or number < 1:
            raise ValueError("Invalid open Dependabot pull request")
        created = datetime.fromisoformat(pull["created_at"])
        age = now - created
        comments = records(f"{api}/issues/{number}/comments?per_page=100")
        count = banners(pull) + sum(banners(comment) for comment in comments)
        if os.getenv("CI_VERBOSE") == "true":
            print(f"PR #{number} open for {age.days} days with {count} rebase banners")
        if age > timedelta(days=14) or count > 2:
            failures.append((number, age.days, count))
    return failures


if __name__ == "__main__":
    try:
        findings = stalled(os.environ["GITHUB_REPOSITORY"], datetime.now(UTC))
    except (subprocess.CalledProcessError, KeyError, TypeError, ValueError) as error:
        sys.exit(f"::error::Dependabot health unknown. Check the GitHub API response. {error}")
    for number, days, count in findings:
        print(f"::error::Review stalled Dependabot PR #{number}, open for {days} days with {count} rebase banners.")
    sys.exit(int(bool(findings)))
