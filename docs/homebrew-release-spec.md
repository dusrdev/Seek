# Homebrew release channel

Target release is Seek 2.1.0. Bump the version after the feature is implemented and verified.

## Current state

`dusrdev/homebrew-tap` already installs Seek 2.0.0 on macOS and Linux for ARM64 and x86-64. The formula uses four checksummed NativeAOT ZIPs from the Seek GitHub release. Both Linux installs passed the tap’s first CI run. Seek’s release workflow does not yet update the tap, and `seek check-for-updates` currently treats a Homebrew installation as unknown. [Tap formula](https://github.com/dusrdev/homebrew-tap/blob/main/Formula/seek.rb) · [Linux CI run](https://github.com/dusrdev/homebrew-tap/actions/runs/47110468292) · [Seek release workflow](../.github/workflows/publish-release.yml)

## Installation and updates

Document `brew install dusrdev/tap/seek` for macOS 14 or later and Linux with glibc 2.34 or later on the two supported architectures. The fully qualified formula name also identifies the upgrade target. Keep the same requirement and executable name as the current tap formula.

`seek check-for-updates` identifies a verified Homebrew installation, then reports what the managing Homebrew installation sees in its local tap metadata. On a newly published release that has not reached the local tap, describe the result in terms of local metadata and mention `brew update` as the manual refresh. The check itself runs without automatic refresh, installs, link changes, or upgrades. Releases on GitHub or NuGet do not determine what Homebrew can upgrade. [Homebrew commands](https://docs.brew.sh/Manpage.html) · [Querying Homebrew JSON](https://docs.brew.sh/Querying-Brew)

| Result | Output |
| --- | --- |
| Homebrew offers an upgrade for the running installation | Show the available version and `brew upgrade dusrdev/tap/seek`. When a different `brew` on `PATH` would target a different prefix, show the safely quoted path to the managing `brew`. |
| No upgrade is offered | Report that Homebrew’s local metadata shows no available upgrade. If Homebrew reports a pin or another installed keg that explains the result, make that clear and give upgrade guidance only when it applies to the running copy. |
| Ownership cannot be verified | Use the existing unknown-install output and informational GitHub comparison. |
| Verified Homebrew install with a failed query | Report a concise failure on stderr. |

Preserve the command’s `int` results. Success, including unknown ownership with a successful GitHub lookup, and caller cancellation return `0`. A failed check returns `1`. Handle expected library and subprocess errors through these results without deliberately throwing. Format output using the existing `check-for-updates` style, PrettyConsole, and `CliPalette`. Keep lookup and process handling bounded and cancellable. [Existing CLI contract](channel-aware-updates-spec.md) · [Command](../src/Seek.Cli/Commands.CheckForUpdates.cs)

### Ownership and availability

- Start from the resolved running payload. Verify its exact keg, installed version, and receipt or other manager metadata tying it to `dusrdev/tap/seek`. Confirm the Homebrew executable manages that Cellar before querying availability. Support symlinked launches, direct keg launches, and non-default prefixes when this evidence is available. A name, version, prefix, or unrelated inventory entry alone is insufficient.
- Validate receipt fields and their agreement with Homebrew’s inventory against real installs before choosing the minimal detection mechanism. If records are missing, malformed, stale, or conflicting, fall back to unknown unless ownership was already verified and the subsequent availability query failed.
- Use `brew info --formula --json=v2 dusrdev/tap/seek` with `HOMEBREW_NO_AUTO_UPDATE=1`. The verified response includes formula identity, `installed`, `linked_keg`, `outdated`, `pinned`, `versions.stable`, and `revision`. It exits `0` for valid current, outdated, pinned, and multiple-keg results. `brew outdated` exits `1` for both outdated formulas and query failures, and can return an empty list while an older keg still exists. Parse machine-readable output, tolerate unrelated fields, and preserve Homebrew’s formula revision semantics. [Probe results](homebrew-release-tasks.md#verification-results) · [Querying Homebrew JSON](https://docs.brew.sh/Querying-Brew)
- Add the route in [`SeekInstallation.cs`](../src/Seek.Cli/SeekInstallation.cs), [`UpdateSources.cs`](../src/Seek.Cli/UpdateSources.cs), and the command. Keep it within `Seek.Cli` and NativeAOT-friendly. Preserve the existing .NET, WinGet, and GitHub routes.

## Release automation

Add a Homebrew job to **Publish Release** that runs on `main` for stable versions once the version’s GitHub release is complete. It must run both after a fresh upload and when a rerun reuses an existing complete release. It can run independently of NuGet and WinGet and reuses the existing release architecture and build outputs.

Use the exact published release tag and its four assets named `seek-osx-arm64.zip`, `seek-osx-x64.zip`, `seek-linux-arm64.zip`, and `seek-linux-x64.zip`. Resolve URLs and trusted SHA-256 digests for those assets. Reject a draft, prerelease, missing asset, or invalid metadata as applicable before any tap write. Update only the Seek formula’s version, URLs, and digests and preserve its platform requirements, install logic, and test. Validate the generated formula and treat the four changes as one update. [GitHub release asset metadata](https://docs.github.com/en/rest/releases/assets#get-a-release-asset)

Use a GitHub App installation token scoped to the tap for contents and pull requests. Keep the identity and key in approved GitHub Actions configuration and obtain the token only for the publishing step. The proposed flow opens or reuses a version-specific tap PR so the existing tap CI runs before the change merges. The formula becomes available to users when that update merges. A rerun skips an already published matching formula, reuses the same pending PR, and never downgrades the tap if a newer stable version is already published. Treat a same-version digest mismatch as an error requiring investigation. [Cross-repository GitHub App authentication](https://docs.github.com/en/apps/creating-github-apps/authenticating-with-a-github-app/making-authenticated-api-requests-with-a-github-app-in-a-github-actions-workflow)

## Acceptance criteria

- Both macOS and both Linux archives resolve to the correct formula stanzas and match the published digests. A dry run against 2.0.0 reports that the tap already matches.
- A fresh release or repaired release with complete assets can prepare one tap PR. Retrying reuses that PR or skips a merged update. A missing asset, failed GitHub lookup, or changed same-version digest leaves the tap untouched and explains the cause.
- The running Homebrew payload gets Homebrew guidance on macOS and Linux. A same-version copy outside the keg, an unrelated tap, and an unrelated Homebrew prefix never receive that installation’s upgrade command.
- A stale local tap, unavailable client, pin, multiple kegs, timeout, and caller cancellation produce accurate results through the existing CLI output and exit conventions.
- Verification includes the CLI tests and installed NativeAOT smoke tests on supported hosts. See the [implementation tasks](homebrew-release-tasks.md).
