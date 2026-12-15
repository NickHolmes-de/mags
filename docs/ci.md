# CI

GitHub Actions builds and tests the repo on GitHub's hosted Windows runners (ADR 0056). What a workflow may run and what its token may do are `docs/security/development.md` "The Workflows on GitHub" (DEV-19, DEV-20).

## The Build and Test Workflow

`.github/workflows/ci.yml` runs on each push to `main` and each pull request:

- **On `windows-latest`**, since the app is Windows-only. A newer run of a pull request cancels the one before it, so that only its latest commit's result is waited for. On `main`, every commit's run finishes, so that a failure can be traced to the commit that brought it.
- **The restore is locked** (`RestoreLockedMode`, set in `Directory.Build.props` when `CI` is `true`, which GitHub's runners set), so that a restore that would change a lock file fails rather than building packages no lock file pinned.
- **The SDK** comes from `actions/setup-dotnet`, at the version `global.json` pins. The pin is exact (`rollForward: disable`), so that CI builds with the SDK the developer's PC builds with: each SDK adds its own runtime version's references to the AOT compiler and the trimmer, and a newer patch than the lock files were written with fails the locked restore (#746). See "Updating the SDK".
- **PSScriptAnalyzer 1.25.0** is downloaded from the PowerShell Gallery and checked by its package's SHA-256 before it is unpacked into the user's modules (DEV-10), since the runner's own copy may be another version, and another version finds other things.
- **`scripts/check.ps1 -Configuration Release`** then analyses, builds and tests, as on the developer's PC (`CLAUDE.md` "Build and Test"). Release is the configuration a package is built in.
- **Nothing is uploaded and nothing is cached** (DEV-20). The logs are public, which is safe, since the tests use made-up data only (DEV-7).
- **It doesn't publish or pack**, so the C++ build tools' link step and the privacy scan don't run here. A package is the release workflow's (`docs/app-install.md` "The Release Workflow").

A test that relies on what only the developer's session has, such as Credential Manager or a device, may fail on a runner. Such a test is filed as a `bug` when CI first finds it.

## Updating an Action

Each action is pinned to the full commit SHA of a release, with the release's tag in a comment beside it. To move to a newer release, read its notes, then take its commit: `gh api repos/actions/<name>/commits/<tag> --jq .sha`. A new action is the developer's decision, and only GitHub's own are allowed (DEV-19).

## Updating the SDK

Install the new SDK on the developer's PC, set its version in `global.json`, refresh the lock files with `dotnet restore Mags.slnx --force-evaluate`, and run `pwsh scripts/check.ps1`. The pin and the lock files go in one commit, so that CI never sees one without the other. The same steps are forced when an update on the PC, such as Visual Studio's, replaces the pinned SDK with a newer patch: the build then stops with "A compatible .NET SDK was not found" until the pin is moved.

## The Repo's Settings

Set by the developer, under the repo's Settings, Actions, General, so that the settings hold even if a workflow is changed by mistake:

- **Actions permissions**: allow actions created by GitHub only, with SHA pinning required.
- **Fork pull request workflows from outside collaborators**: require approval for all outside collaborators.
- **Workflow permissions**: read repository contents and packages permissions, and pull requests not allowed to be created or approved.

`gh api repos/NickHolmes-de/mags/actions/permissions`, `…/actions/permissions/workflow` and `…/actions/permissions/fork-pr-contributor-approval` show them.
