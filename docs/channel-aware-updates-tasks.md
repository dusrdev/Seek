# Channel-aware update check tasks

Use the [feature spec](channel-aware-updates-spec.md) for the CLI contract and acceptance criteria.

## 1. Verify installed layouts and WinGet behavior

- [ ] Pack and install Seek in disposable environments using the repository’s .NET SDK and existing package workflow. Record the running payload paths and the metadata needed to match global, custom-path, and local tools. Cover a native RID package and the framework-dependent `any` package, including the Windows shim launch.
- [ ] On Windows, inspect `dusrdev.Seek` portable registrations and the path observed when launching via the alias and directly. Verify user and machine scope, available registry views, and an install with a custom location.
- [ ] Verify the scoped `winget list` query when an upgrade is available, when none is available, and when the client or source fails. Record the supported exit behavior so the implementation can distinguish a failed lookup from a successful empty result without parsing localized text.

## 2. Implement detection and update reporting

- [ ] Add an internal install detector in `src/Seek.Cli`. Return the running payload path, the matched installer, and the scope or path needed for that installer’s command. Use unknown for unverified or conflicting evidence.
- [ ] Update [`Commands.CheckForUpdates.cs`](../src/Seek.Cli/Commands.CheckForUpdates.cs) to route through one availability source per outcome. Reuse the NuGet request, add the GitHub fallback for unknown installs, and run the scoped WinGet read-only query only for verified WinGet installations.
- [ ] Replace the update command’s explicit throws with outcome checks. Handle expected framework and client exceptions where they occur. Keep HTTP and process work bounded and cancellable, distinguish caller cancellation from timeouts, and return the specified `int` from the handler.
- [ ] Follow the existing `check-for-updates` formatting with PrettyConsole and `CliPalette`. Keep the concise status sentence, inline version highlights, and separate update guidance. Use the output pipes specified in the spec. Capture WinGet output and display its result or error details through the same formatting path. Keep process arguments separate from shell command text, and handle spaces and metacharacters in displayed tool paths.

## 3. Verify CLI behavior

- [ ] Extend [`CommandsCheckForUpdatesTests.cs`](../tests/Seek.Cli.Tests/CommandsCheckForUpdatesTests.cs) with deterministic coverage for result routing and output. Invoke the handler with separate `ConsoleContext.Out` and `ConsoleContext.Error` writers. Assert the returned code, status text, and output pipe for newer, equal, older, prerelease, malformed, and unavailable results as applicable. Cover WinGet empty results, errors, timeouts, and caller cancellation without depending on live feeds. Verify redirected output stays readable without terminal styling.
- [ ] Cover detection for both .NET package layouts, custom tool roots, missing or ambiguous manifests, WinGet scope and alias matches, stale registrations, and a standalone copy alongside a registered install. Verify that an install record for another payload never changes the suggested route.
- [ ] Run `dotnet run --project tests/Seek.Cli.Tests`. Smoke-test installed artifacts on Windows and on a Unix RID supported by the release workflow. On Windows, launch each copy explicitly from a machine with both WinGet and the .NET tool installed, then repeat with a copied release executable. Verify that the native artifact publishes with the repository’s existing AOT and trimming settings.

## 4. Align release documentation

- [ ] Ask whether to update `README.md`, `CHANGELOG.md`, and `.agents/skills/seek-file-search` for the new public behavior, as required by [`AGENTS.md`](../AGENTS.md).
- [ ] When preparing the release, review the changelog, `<PackageReleaseNotes>` in `Seek.Cli.csproj`, and the bundled skill together. Describe the user-visible change and verify the release notes agree on the supported update routes.
