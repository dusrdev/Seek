# Homebrew release channel tasks

Use the [feature spec](homebrew-release-spec.md) for the release and CLI contracts. The tap and its initial 2.0.0 formula are already live.

## 1. Verify Homebrew installation and update behavior

- [x] On macOS and GitHub-hosted Linux, install `dusrdev/tap/seek` and record the Homebrew version, executable path, Cellar path, resolved Seek path, and receipt fields that prove the owning tap and keg. Verify the usual linked command, `opt` link, and direct keg executable. Cover non-default prefixes when available. Use remote CI for Linux tests. Get the user’s explicit confirmation before any VM-related action on their Mac.
- [x] Capture machine-readable responses and exit codes for current and outdated formulas, a pin, two installed kegs, a missing formula, and a failed query. Use disposable fixtures or a test tap to exercise version lag without publishing a production update. Confirm which query reports actionable upgrades without refreshing the tap.
- [x] Record which paths and metadata are required for reliable ownership and what to report if a different `brew` is first on `PATH` or if the managing executable is missing.

### Verification results

- Apple Silicon macOS used Homebrew `7.0.19-20-gd717190` at `/opt/homebrew/bin/brew` with Cellar `/opt/homebrew/Cellar`. The existing tap installation was originally installed with `7.0.19-4-g067f2dc`. Linux x86-64 and ARM64 installed with Homebrew `7.0.19` at `/home/linuxbrew/.linuxbrew/bin/brew` with Cellar `/home/linuxbrew/.linuxbrew/Cellar`. The prefix `bin/seek` link, `opt/seek/bin/seek` link, and direct keg executable all resolved to `<cellar>/seek/2.0.0/bin/seek` and reported `2.0.0`. [Linux x86-64 probe](https://github.com/dusrdev/Seek/actions/runs/47112633132/job/144275144475) · [Linux ARM64 probe](https://github.com/dusrdev/Seek/actions/runs/47112633132/job/144275144960)
- A second macOS Homebrew installation in a disposable prefix with spaces installed the same official formula and passed all three launch checks. The usual `brew` on `PATH` continued reporting `/opt/homebrew/Cellar`. The second prefix’s `bin/brew` reported its own Cellar and the correct formula and linked keg.
- The keg’s sibling `INSTALL_RECEIPT.json` contains `source.tap` equal to `dusrdev/tap`, `source.spec` equal to `stable`, and `source.versions.stable` equal to the installed Seek version. `source.path` points to the tap’s `Formula/seek.rb`. The tap Git SHA is historical and need not match the current tap checkout. Check the exact payload and receipt, confirm the candidate `brew` reports the same Cellar, and verify the fully qualified formula and keg in `brew info` before reporting status.
- On both Linux runners, disposable local formula edits exposed `2.0.1` and `2.0.2` using the original ZIP. These were package-metadata probes, with no Seek builds or tap commits for those test versions. The tap Git HEAD stayed fixed throughout the checks with `HOMEBREW_NO_AUTO_UPDATE=1`.

| State | `brew info --formula --json=v2` | `brew outdated --formula --json=v2` |
| --- | --- | --- |
| Current version installed | `0`, `outdated: false` | `0`, empty `formulae` |
| Newer formula in local metadata | `0`, `outdated: true`, `pinned: false` | `1`, entry with `current_version` and `installed_versions` |
| Outdated and pinned | `0`, `outdated: true`, `pinned: true` | `1`, entry with `pinned: true` and `pinned_version` |
| Two kegs and newest already installed | `0`, both in `installed`, latest in `linked_keg`, `outdated: false` | `0`, empty `formulae` |
| Two kegs and a newer formula | `0`, both in `installed`, `outdated: true` | `1`, entry lists both older versions |
| Formula revision increases at the same Seek version | `0`, `versions.stable: "2.0.0"`, `revision: 1`, `outdated: true` | `1`, `current_version: "2.0.0_1"` |
| Missing formula or unreadable formula | `1`, no usable JSON | `1`, no usable JSON |

Use the `info` result as the availability source. A pinned formula can be outdated without offering an actionable upgrade. With multiple kegs, match the exact running keg and use `linked_keg` to explain a newer installed copy when relevant. An older direct keg path will not change after upgrading the formula.

Use the executable that verifies the resolved Cellar. If the first `brew` on `PATH` reports a different Cellar, test the candidate derived from the keg’s prefix and display that executable’s safely quoted path in upgrade instructions. If no executable can verify the Cellar, report unknown and omit Homebrew upgrade guidance. If the correct manager has already established ownership and the subsequent `info` query fails, report a failed check.

## 2. Add tap publishing to the release workflow

- [x] Record the tap PR and merge flow, App setup, and required permissions for `dusrdev/homebrew-tap` in [`CONTRIBUTING.md`](../CONTRIBUTING.md).
- [x] Add the Homebrew job to [`publish-release.yml`](../.github/workflows/publish-release.yml). Use the existing version and the same release readiness conditions used for WinGet. Allow reuse of existing assets, keep the job independent from NuGet and WinGet, and restrict writes to stable releases from `main`.
- [x] Resolve the four GitHub ZIP URLs and SHA-256 digests and update `Formula/seek.rb` in the tap as one validated change. Keep the existing Ruby install and test blocks intact. Provide a dry run against a disposable formula copy without tap write credentials.
- [x] Implement no-op behavior for a matching formula or a newer version already published, and reuse an open PR for the target version. Test missing and invalid release data, mismatched same-version checksums, a successful update, and an identical rerun. Lint the workflow.
- [x] Configure the tap GitHub App and its two Seek Actions secrets. Verify that Actions can mint a token with the requested permissions scoped to `dusrdev/homebrew-tap`. [Credential verification](https://github.com/dusrdev/Seek/actions/runs/47117937958)
- [ ] Verify that the App can submit a tap PR and that the tap’s install checks start before merging the first automated update.

The dry run against the live 2.0.0 release and tap was a no-op. Local fixtures covered a 2.1.0 formula bump, invalid release metadata, and retrying an existing branch or PR. The live credential check made read-only requests. PR creation and PR-triggered CI remain to be verified on the first formula update.

## 3. Add Homebrew-aware update checks

- [x] Extend the internal install detector after task 1. Match the actual running payload to its keg and official tap and associate it with the correct Homebrew executable. Keep copied and unverified binaries on the unknown route.
- [x] Add the read-only Homebrew availability query and route it through `check-for-updates`. Respect pins and multiple kegs based on the verified behavior. Pass subprocess arguments separately, disable automatic refresh, and stop the process on cancellation or timeout.
- [x] Render Homebrew status and upgrade instructions with the existing PrettyConsole palette and output pipes. Preserve the previous return-code contract and handle expected failures without deliberately throwing.
- [x] Extend the existing channel and command tests for the verified layouts, wrong tap, wrong prefix, copied binary, stale metadata, multiple kegs, pins, errors, and cancellation. Run `dotnet run --project tests/Seek.Cli.Tests`. Verify the installed NativeAOT command on macOS and both Linux runner architectures. Check the existing .NET, WinGet, and unknown routes for regressions.

The macOS suites passed 89 CLI and 22 core tests. The NativeAOT build identified linked, `opt`, and direct keg launches from a disposable prefix containing spaces while a different `brew` was first on `PATH`. It reported a formula revision separately from the Seek version, recognized newer linked and unlinked kegs, and used GitHub for a standalone copy. A subprocess probe verified that Ctrl-C returned `0` and a timeout returned `1`, with the child process stopped in both cases.

NativeAOT smoke tests and the CLI tests passed on hosted Linux x86-64 and ARM64. The smoke tests used the official tap installation and local formula edits to exercise current, outdated, pinned, older-keg, copied-binary, and failed-query cases. [Linux verification run](https://github.com/dusrdev/Seek/actions/runs/47119929834)

## 4. Update Seek’s documentation

- [x] Confirm the README, changelog, and bundled skill updates with the user as described in [`AGENTS.md`](../AGENTS.md).
- [x] Add Homebrew installation and supported platforms to [`README.md`](../README.md). Explain the Homebrew update route and that `seek check-for-updates` reports local metadata without refreshing it. Add configuration and recovery instructions to [`CONTRIBUTING.md`](../CONTRIBUTING.md).
- [x] Review [`CHANGELOG.md`](../CHANGELOG.md), the `<PackageReleaseNotes>` in [`Seek.Cli.csproj`](../src/Seek.Cli/Seek.Cli.csproj), and the [bundled skill](../.agents/skills/seek-file-search/SKILL.md) together. Record new CLI behavior in the `## 2.1.0` changelog section, preserve the released 2.0.0 notes, and keep NuGet notes focused on NuGet users.

## 5. Bump the version after feature verification

- [x] Once the feature passes verification, set `<Version>` to `2.1.0` in [`Seek.Cli.csproj`](../src/Seek.Cli/Seek.Cli.csproj) and replace the 2.0.0 `<PackageReleaseNotes>` with a short 2.1.0 summary for NuGet users. Confirm the project version matches `seek --version`, the package version, and the `## 2.1.0` changelog section used by the release workflow.

The locally packed `Seek`, `Seek.any`, and `Seek.osx-arm64` manifests all have version `2.1.0` and the new release notes. Seek installed from the local feed into a temporary tool directory and reported `2.1.0` with `--version`.
