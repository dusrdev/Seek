# Homebrew release channel tasks

Use the [feature spec](homebrew-release-spec.md) for the release and CLI contracts. The tap and its initial 2.0.0 formula are already live.

## 1. Verify Homebrew installation and update behavior

- [ ] On macOS and GitHub-hosted Linux, install `dusrdev/tap/seek` and record the Homebrew version, executable path, Cellar path, resolved Seek path, and receipt fields that prove the owning tap and keg. Verify the usual linked command, `opt` link, and direct keg executable. Cover non-default prefixes when available. Use remote CI for Linux tests. Get the user’s explicit confirmation before any VM-related action on their Mac.
- [ ] Capture machine-readable responses and exit codes for current and outdated formulas, a pin, two installed kegs, a missing formula, and a failed query. Use disposable fixtures or a test tap to exercise version lag without publishing a production update. Confirm which query reports actionable upgrades without refreshing the tap.
- [ ] Record which paths and metadata are required for reliable ownership and what to report if a different `brew` is first on `PATH` or if the managing executable is missing.

## 2. Add tap publishing to the release workflow

- [ ] Confirm the proposed tap PR and merge flow before configuring cross-repository credentials. Record the App setup and permissions for `dusrdev/homebrew-tap` and the maintainer steps in [`CONTRIBUTING.md`](../CONTRIBUTING.md).
- [ ] Add the Homebrew job to [`publish-release.yml`](../.github/workflows/publish-release.yml). Use the existing version and the same release readiness conditions used for WinGet. Allow reuse of existing assets, keep the job independent from NuGet and WinGet, and restrict writes to stable releases from `main`.
- [ ] Resolve the four GitHub ZIP URLs and SHA-256 digests and update `Formula/seek.rb` in the tap as one validated change. Keep the existing Ruby install and test blocks intact. Add a way to exercise the formula update locally or in CI without tap write credentials.
- [ ] Implement no-op behavior for a matching formula or a newer version already published, and reuse an open PR for the target version. Test missing and invalid release data, mismatched same-version checksums, a successful update, and an identical rerun. Lint the workflow and verify that tap CI runs for the generated PR before the first production use.

## 3. Add Homebrew-aware update checks

- [ ] Extend the internal install detector after task 1. Match the actual running payload to its keg and official tap and associate it with the correct Homebrew executable. Keep copied and unverified binaries on the unknown route.
- [ ] Add the read-only Homebrew availability query and route it through `check-for-updates`. Respect pins and multiple kegs based on the verified behavior. Pass subprocess arguments separately, disable automatic refresh, and stop the process on cancellation or timeout.
- [ ] Render Homebrew status and upgrade instructions with the existing PrettyConsole palette and output pipes. Preserve the previous return-code contract and handle expected failures without deliberately throwing.
- [ ] Extend the existing channel and command tests for the verified layouts, wrong tap, wrong prefix, copied binary, stale metadata, multiple kegs, pins, errors, and cancellation. Run `dotnet run --project tests/Seek.Cli.Tests`. Verify the installed NativeAOT command on macOS and both Linux runner architectures. Check the existing .NET, WinGet, and unknown routes for regressions.

## 4. Update Seek’s documentation

- [ ] Confirm the README, changelog, and bundled skill updates with the user as described in [`AGENTS.md`](../AGENTS.md).
- [ ] Add Homebrew installation and supported platforms to [`README.md`](../README.md). Explain the Homebrew update route and that `seek check-for-updates` reports local metadata without refreshing it. Add configuration and recovery instructions to [`CONTRIBUTING.md`](../CONTRIBUTING.md).
- [ ] Review [`CHANGELOG.md`](../CHANGELOG.md), the `<PackageReleaseNotes>` in [`Seek.Cli.csproj`](../src/Seek.Cli/Seek.Cli.csproj), and the [bundled skill](../.agents/skills/seek-file-search/SKILL.md) together. Record new CLI behavior in the `## 2.1.0` changelog section, preserve the released 2.0.0 notes, and keep NuGet notes focused on NuGet users.

## 5. Bump the version after feature verification

- [ ] Once the feature passes verification, set `<Version>` to `2.1.0` in [`Seek.Cli.csproj`](../src/Seek.Cli/Seek.Cli.csproj). Confirm it matches `seek --version`, the package version, and the `## 2.1.0` changelog section used by the release workflow.
