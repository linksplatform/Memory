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
commit. They create a GitHub release after NuGet publication succeeds. The C++
release also includes the source ZIP and Conan archive. To retry a failed
release after correcting its cause, dispatch `csharp.yml` on `main`, or dispatch
`deploy-cpp.yml` on `main` with **publish** selected. The workflow resumes the
saved version, then dispatches another run if that package has queued fragments.

Saving the release commit requires write access to `main`. If the branch
restricts pushes, install a release GitHub App on this repository with
**Contents: Read and write** and allow that App to push in the `main` branch
rule. Set the repository variable `RELEASE_APP_CLIENT_ID` to the App's client ID
and the repository secret `RELEASE_APP_PRIVATE_KEY` to its private key. With no
App configured, the workflow uses its built-in GitHub Actions token.

NuGet.org publication requires a valid `NUGET_TOKEN` with permission for the
package, or a NuGet Trusted Publishing policy for the corresponding workflow
file and the `NUGET_USER` repository variable.
