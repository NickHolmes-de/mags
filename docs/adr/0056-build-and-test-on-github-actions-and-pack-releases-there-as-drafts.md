# Build and Test on GitHub Actions, and Pack Releases There as Drafts

## Status

Accepted, 2026-12-14.

## Context

The repo has no CI. Every build, test and package is run on the developer's PC (`CLAUDE.md` "Build and Test", `docs/app-install.md` "Building a Release"). In the session that asked for this ADR, the developer asked for CI that builds, tests and packages, with full control over what becomes public.

What bounds the choice:

- **The repo is public.** On GitHub, a public repo's workflow logs can be read by anyone. A workflow's uploaded artifacts can be downloaded by any signed-in user for up to 90 days. A release is public once it is published. A draft release is seen only by those with write access to the repo, which here is the developer alone, and a draft's tag is created only when it is published.
- **Publishing is not decided** (`docs/brief.md` "Phases", `[Public]` in `docs/security/README.md` "The Phases"). ADR 0045 left GitHub's releases as the update feed to publishing. So a package CI makes must stay unseen until the developer publishes it.
- **The privacy scan's patterns are kept off the repo** (`docs/security/README.md` "The Privacy Scan"), so a runner can't scan without them. The developer decided that it needn't scan, since a runner builds only what is public already: the checkout of a pushed commit, the pinned packages and tools, each checked by its SHA-256, and the runner's own paths (DEV-5).
- **A runner is a new place where code runs with the repo's token** (T25). An action is code someone else wrote, and in a public repo a pull request from a fork runs the workflow too.
- **The build is Windows-only and NativeAOT**, so it needs a Windows runner with the C++ build tools. GitHub's hosted Windows runners have them, and cost nothing on a public repo.

## Decision

**The repo builds and tests every push and pull request on GitHub's hosted Windows runners. A release is packed on a runner only when the developer starts it by hand, and it lands as a draft release that only the developer sees, until they publish it. The runner doesn't run the privacy scan, since everything it builds from is public.**

- **GitHub Actions, on GitHub's hosted `windows` runners.** Never a self-hosted runner, since a fork's pull request would then run on a PC.
- **Only GitHub's own actions**, such as `actions/checkout` and `actions/setup-dotnet`, each pinned to a full commit SHA, so that a moved tag can't change what runs (T25). The release is made with `gh`, which the runner already has, not with a third-party action. Another action is the developer's decision, as a package is.
- **The token reads only, except in the release job.** Every workflow sets `permissions: contents: read`, and only the job that creates the draft gets `contents: write`. No workflow runs on `pull_request_target`, and none takes a secret.
- **CI runs `scripts/check.ps1 -Configuration Release`** on each push to `main` and each pull request. It uploads nothing, so that a build is never handed out by the back door.
- **The release workflow runs only from `workflow_dispatch` on `main`**, which only those with write access can start. It publishes and packs with `scripts/publish.ps1` and `scripts/pack.ps1` from a clean checkout, then creates a draft release that holds the installer, the full package, the delta, the feed's files and their SHA-256s. Publishing the draft is the developer's own click, and it is the `[Public]` decision, not this one.
- **The order of releases follows the GitHub releases**, drafts included. A version must be above the latest of them, and the delta is made from that release's full package. `artifacts/releases/` on the developer's PC stays their own feed for trying a build.
- **The privacy scans (DEV-6, DEV-16) bind a build made on the developer's PC.** A package built on a runner skips them, and every other check of the pack still runs (DEV-15, DEV-17, DEV-18). The detail is in `docs/security/development.md`.
- **Nothing here sets a default update feed.** The settings' `updateFeed` stays empty by default (ADR 0045) until publishing decides it.

## Alternatives

- **Pack on every push and upload the package as an artifact.** Not chosen: any signed-in user can download it, so it would publish the app.
- **Start a release from a pushed tag.** Not chosen: the tag is public before the developer has seen the package. A draft creates its tag when it is published.
- **The privacy patterns as an Actions secret, so that the runner scans.** Not chosen: the developer's details would be held on GitHub, to scan inputs that are already public.
- **Third-party actions to build releases**, such as one that uploads release assets. Not chosen: each is code from another publisher, run with a token that writes, and `gh` does the same job.
- **A self-hosted runner on the developer's PC.** Not chosen: a fork's pull request could run code on it.
- **No CI, as now.** Not chosen: a build broken on a clean checkout, such as one that relies on a file only the developer's PC holds, goes unseen until a release.

## Consequences

- A new threat, a workflow or an action run with the repo's token, goes into `docs/security/threats-by-boundary.md` with its requirements in `docs/security/development.md`. There DEV-6 and DEV-16 are narrowed to builds on the developer's PC.
- `scripts/pack.ps1` gains a way to run on a runner. It skips the privacy scans and reads the latest GitHub release for the version and the delta, and it refuses that way anywhere but on a runner.
- The repo's settings are set by hand: Actions allowed only for GitHub's own actions, the default token read-only, and approval required for every outside contributor's workflow run.
- A test that relies on the developer's session, such as one using Credential Manager, a named pipe or a device, may fail on a runner. Each one is fixed or filed when CI first runs.
- `docs/app-install.md` "Building a Release" gains the release workflow, and `CLAUDE.md` "Build and Test" names the workflows.
- The tasks that build it, one session each, in this order:
  1. Add the threat and the requirements, and the CI workflow.
  2. Add the release workflow and `scripts/pack.ps1`'s way on a runner.

  Each is committed with its documents. The developer pushes it and sees the first run, since only a push runs a workflow.
