<!-- markdownlint-disable-next-line MD043 -->
# Changelog fragments

Add a new `changelog.d/<id>.<package>.<bump>.md` for each package changed by your
pull request. Use a unique ID such as the issue number, `csharp` or `cpp` for
the package, and `major`, `minor`, or `patch` for the version bump. For example,
`123.csharp.patch.md` would describe a C# bug fix. Use `major` for a breaking
change, `minor` for new functionality, and `patch` for fixes. Write a short
Markdown paragraph describing the change from a package user's perspective.

The PR check requires a new fragment for each package whose shipped files
change. Changes confined to tests, examples, CI, or repository documentation
can include a fragment to request a release. When several fragments are queued
for a package, its release uses their highest bump and removes the consumed
files in the same commit that updates the version, package notes, and
[changelog](../CHANGELOG.md).

On `main`, the C# and C++ workflows build and publish from the saved release
commit. They create a GitHub release after NuGet accepts the package and an
anonymous download confirms its ID and version. The C++ release also includes
the source ZIP and Conan archive. Each workflow resumes the saved version
first, then dispatches another run if that package has queued fragments.

Before retrying a failed release, check for runs already triggered on `main` and check
NuGet and GitHub Releases for the exact version. Avoid duplicate runs and
never republish an existing version. If a retry is needed, dispatch
`csharp.yml` on `main`, or dispatch `deploy-cpp.yml` on `main` with **publish**
selected. Verify the public package and GitHub release for both the saved
version and any follow-up release.

Saving the release commit requires write access to `main`. If the branch
restricts pushes, install a release GitHub App on this repository with
**Contents: Read and write** and allow that App to push in the `main` branch
rule. Set the repository variable `RELEASE_APP_CLIENT_ID` to the App's client ID
and the repository secret `RELEASE_APP_PRIVATE_KEY` to its private key. With
both App settings unset, the workflow uses its built-in GitHub Actions token.
A protected branch may still permit this writer. GitHub evaluates the actual
push against the current rules. Before staging a new release, CI rejects
partial App settings and missing NuGet credentials together. An empty queue
needs neither. Retrying a saved commit needs NuGet access but requires no
new push.

## NuGet authentication

On `main`, a read-only job checks for a saved release or queued fragments
before authenticating. The writer rechecks the queue under the shared lock.

With `NUGET_USER` set, [Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing)
requires a successful OIDC exchange and a nonempty key. A failed exchange
stops preparation even if `NUGET_TOKEN` is set. Configure three policies for
`linksplatform/Memory`, scoped to new versions with no environment.

| Workflow identity | Exact package IDs |
| --- | --- |
| `prepare-release.yml` (shared login) | `Platform.Memory`, `Platform.Memory.TemplateLibrary` |
| `csharp.yml` (upload) | `Platform.Memory` |
| `deploy-cpp.yml` (upload) | `Platform.Memory.TemplateLibrary` |

The reusable workflow authenticates under its own filename. Each caller logs
in again for the actual push. Only the upload establishes permission for the
new version. An older version's `verifykey` response can be inconclusive even
after a successful exchange, so OIDC skips that probe.

With `NUGET_USER` unset, the [static key check](../scripts/check-nuget.sh)
requires a package-scoped `NUGET_TOKEN` and verifies it against an existing
public version. A missing key, a denial or an unknown result stops preparation.

## Diagnosing a blocked release

A GH006 or GH013 rejection stops preparation immediately. Check the push
restriction and any matching rulesets for the installed App. A workflow's
write permission alone cannot authorize a protected push. Configure both App
settings together. Keep the protection in place. Rerun the affected workflow
on main after granting the App access. Only a non-fast-forward race causes a
fresh calculation and retry. A failed push produces no publication reference.

The changelog check also rejects hand-edited package versions. CI previews
the generated version on a PR without requiring publishing credentials.

For HTTP 401 or 403, check the workflow policy and `NUGET_USER` or the static
key's expiry, package owner, push permission and package ID. For an unknown
static key result (including HTTP 400), check registry availability and the
reference version before retrying. Set the repository variable `CI_VERBOSE=true`
for attempt and status details. No credentials are printed.
