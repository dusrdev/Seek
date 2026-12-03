# Channel-aware update checks

## Problem

`seek check-for-updates` compares the version reported by `seek --version` with the NuGet feed and prints all three update routes. A user with multiple Seek installations can follow those instructions and update a different copy from the one their shell runs. Releases can also reach NuGet, GitHub, and WinGet at different times. [Current command](../src/Seek.Cli/Commands.CheckForUpdates.cs) · [Release workflow](../.github/workflows/publish-release.yml)

## User-visible behavior

Keep the `seek check-for-updates` invocation. Report the installed version, identify the installer that manages the running copy when there is enough evidence, and use that installer’s update route. The command checks and reports availability. It never installs, upgrades, or modifies an installation.

| Running copy | Availability and next step |
| --- | --- |
| .NET global tool | Compare against the latest stable `Seek` version on NuGet.org. When newer, print `dotnet tool update --global Seek`. |
| .NET tool installed with `--tool-path` | Use the same feed and print `dotnet tool update Seek --tool-path <install-directory>` for the verified tool root when newer. Show the directory explicitly and render it safely for paths containing spaces or shell metacharacters. |
| .NET local tool | Use the same feed once the active manifest and payload are tied to each other. When newer, print `dotnet tool update Seek --local --tool-manifest <manifest-path>` with the verified manifest path. |
| WinGet portable package | Ask WinGet for applicable updates with a read-only, noninteractive query for `dusrdev.Seek` in the matched scope. Show WinGet’s result. On a successful query, label `winget upgrade --id dusrdev.Seek --exact --source winget --scope <user-or-machine>` as the next step if the result lists an upgrade. |
| Unknown install, including a manually extracted GitHub binary | Show the path to the running Seek payload and say the install method could not be determined. Compare with the latest stable GitHub release and label that version as an upstream release. The release page is informational. Omit package-manager upgrade commands. |

Use the established `ConsoleApp.EffectiveVersion` as the installed version.

### Return codes

The handler returns a `Task<int>` result through ConsoleAppFramework. Use status checks and `Try` APIs where available. The update command and its helpers must never deliberately throw exceptions. Catch expected exceptions from library calls at the operation boundary and convert them to the appropriate outcome. An unreadable install record can produce an unknown install. An unreadable response from the selected update source is a failed check.

| Outcome | Return code | Output |
| --- | --- | --- |
| Check completed, with or without a newer version | `0` | Print the result to stdout. Unknown install ownership also returns `0` when the upstream check succeeds. |
| Caller canceled the check | `0` | Print `Operation was canceled.` to stdout, consistent with the existing CLI. |
| Check failed | `1` | Print a concise failure and its reason to stderr. This includes an invalid installed version, a malformed response, a timeout, and an unavailable client or feed. |

### Output formatting

Follow the existing `check-for-updates` presentation. Keep status messages as short sentences. When an update is available, use `CliPalette.Warning` for the installed version and `CliPalette.Success` for the available version, then place the applicable update guidance in a separate block. Use `CliPalette.Accent` for paths, commands, and release links, with underlining for links. Keep the up-to-date message simple and use `CliPalette.Danger` for failures. Render through PrettyConsole, reset styles after each highlighted span, and keep the text clear without color. [Current update command formatting](../src/Seek.Cli/Commands.CheckForUpdates.cs) · [CLI palette](../src/Seek.Cli/CliPalette.cs)

Capture WinGet’s output and render its relevant text as part of Seek’s result or failure details through PrettyConsole. Keep WinGet’s table readable and omit its transient progress and terminal control sequences.

## Install detection

Use the running Seek payload as the starting point. For native builds, use the executable path and resolve links as needed. For framework-dependent launches, use the application directory and the verified Seek payload within it. The process executable can be `dotnet` or the Windows tool shim. Compare normalized paths using platform-appropriate rules. A package ID or matching version elsewhere on the machine is insufficient evidence.

- **.NET global and custom tool paths.** Verify the actual `.store` and package layout produced by the supported SDK for both RID-specific native packs and the framework-dependent `any` pack. Confirm the running payload belongs to the installed `Seek` package and its corresponding tool root. Distinguish the SDK’s effective global root from a custom tool root. [Tool install locations](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-tool-install#installation-locations) · [Seek package configuration](../src/Seek.Cli/Seek.Cli.csproj)
- **.NET local tools.** A payload in the NuGet cache may be shared by several manifests. Verify that the manifest selected under the SDK’s normal directory lookup rules resolves `Seek` to the running payload and version. If the manifest cannot be established, use the unknown outcome. [Local tool manifests](https://learn.microsoft.com/en-us/dotnet/core/tools/global-tools#install-a-local-tool) · [Tool update options](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-tool-update)
- **WinGet.** On Windows, read the portable package registration for `dusrdev.Seek` in the applicable user and machine registry views. Match the registered target executable, or resolve its recorded alias and verify the target. Support custom install roots through the registration. Missing, stale, inaccessible, or conflicting records fall back to unknown when they prevent a unique match. [Seek’s WinGet manifest](https://github.com/microsoft/winget-pkgs/blob/master/manifests/d/dusrdev/Seek/1.2.1/dusrdev.Seek.installer.yaml) · [WinGet portable installer implementation](https://github.com/microsoft/winget-cli/blob/master/src/AppInstallerCLICore/PortableInstaller.cpp)

The release workflow stages the WinGet executable from the same Windows publish output it puts in the GitHub ZIP. A copied executable therefore has no reliable channel marker. A package-manager inventory, a default directory prefix alone, or absence from the other managers cannot establish a GitHub install. [Binary packaging](../.github/workflows/publish-release.yml#L318)

## Availability checks

- **NuGet.org.** Reuse the flat-container request and select the highest stable version using NuGet-compatible numeric comparison. Ignore prereleases and normalize equivalent version forms. Describe the result as publication on NuGet.org. Configured package sources, source mapping, and RID resolution still determine what `dotnet tool update` can install. [NuGet package content API](https://learn.microsoft.com/en-us/nuget/api/package-base-address-resource)
- **WinGet.** Use `winget list --id dusrdev.Seek --exact --source winget --scope <user-or-machine> --upgrade-available --disable-interactivity`. WinGet 1.11.510 returned `0` both when an upgrade was listed and when the installed copy had no upgrade. Use the exit code to distinguish a completed query from an error and display WinGet’s result without parsing its localized text. Bound the subprocess and stop it on caller cancellation or timeout. [WinGet list](https://learn.microsoft.com/en-us/windows/package-manager/winget/list) · [WinGet upgrade](https://learn.microsoft.com/en-us/windows/package-manager/winget/upgrade) · [Windows verification](channel-aware-updates-tasks.md#verification-results)
- **GitHub.** For unknown installs, read the official repository’s latest stable release and compare its version tag to `--version`. Use the check as release information only. Equal or older versions mean no newer upstream release was found. [GitHub latest release API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release)

## Implementation boundaries

Keep detection and availability in `Seek.Cli` and run them only from `check-for-updates`. Keep output in PrettyConsole and command routing in ConsoleAppFramework. Use NativeAOT- and trimming-compatible APIs and keep Windows-specific code guarded. Existing packages and release artifacts provide the inputs for detection. A build-time channel marker, packaging changes, and automatic upgrades are outside this feature.

## Acceptance criteria

- Running either copy in a side-by-side WinGet and .NET install reports that copy’s installer and scope, even when the versions are identical.
- A portable WinGet install in a custom directory is detected. A separate copy of the same executable reports unknown.
- The global, custom-path, and unambiguous local .NET tool cases use the appropriate update command. Unresolved local manifests report unknown.
- If NuGet and GitHub list a newer version and WinGet does not offer it, a WinGet installation sees the WinGet result alone.
- Unknown installations show the payload path and GitHub release status without suggesting a package-manager command.
- Missing clients, malformed responses, source failures, timeouts, and caller cancellation produce the specified return codes and output from the handler. Messages use the shared palette and land on the specified output stream.
- The command still works in installed NativeAOT and framework-dependent builds.

See the [implementation tasks](channel-aware-updates-tasks.md).
