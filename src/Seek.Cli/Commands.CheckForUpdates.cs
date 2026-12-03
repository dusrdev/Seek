using System.Text.RegularExpressions;

using ConsoleAppFramework;

using PrettyConsole;

namespace Seek.Cli;

internal static partial class Commands {
	private const string GitHubReleasesUrl = "https://github.com/dusrdev/Seek/releases/latest";

	/// <summary>
	/// Check whether a new version is available.
	/// </summary>
	/// <param name="cancellationToken"></param>
	public static Task<int> CheckForUpdatesAsync(CancellationToken cancellationToken = default) =>
		RunUpdateCheckAsync(ConsoleApp.EffectiveVersion, SeekInstallation.Detect, UpdateSources.QueryWinGetAsync,
			UpdateSources.QueryHomebrewAsync, null, TimeSpan.FromSeconds(30), cancellationToken);

	internal static async Task<int> RunUpdateCheckAsync(
		string appVersion,
		Func<Version, SeekInstallation> detectInstallation,
		Func<string, CancellationToken, Task<UpdateProcessResult>> queryWinGet,
		Func<string, Version, CancellationToken, Task<HomebrewQueryResult?>> queryHomebrew,
		HttpMessageHandler? httpHandler,
		TimeSpan requestTimeout,
		CancellationToken cancellationToken) {
		if (cancellationToken.IsCancellationRequested) return WriteUpdateCheckCanceled();

		if (!UpdateSources.TryParseVersion(appVersion, out var currentVersion)) {
			return WriteUpdateCheckFailure("Seek reported an invalid installed version.");
		}

		SeekInstallation installation = detectInstallation(currentVersion);
		if (cancellationToken.IsCancellationRequested) return WriteUpdateCheckCanceled();

		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(requestTimeout);

		try {
			if (installation.Kind == SeekInstallKind.Unknown && installation.PayloadPath is { } payload) {
				var homebrew = await queryHomebrew(payload, currentVersion, timeout.Token).ConfigureAwait(false);
				if (cancellationToken.IsCancellationRequested) return WriteUpdateCheckCanceled();
				if (timeout.IsCancellationRequested) return WriteUpdateCheckFailure("The update source did not respond in time.");
				if (homebrew is { } result) {
					WriteInstalledVersion(installation with { Kind = SeekInstallKind.Homebrew }, appVersion);
					return WriteHomebrewResult(result);
				}
			}

			WriteInstalledVersion(installation, appVersion);
			if (installation.Kind == SeekInstallKind.WinGet) {
				var result = await queryWinGet(installation.UpdateTarget!, timeout.Token).ConfigureAwait(false);
				if (cancellationToken.IsCancellationRequested) return WriteUpdateCheckCanceled();
				if (timeout.IsCancellationRequested) return WriteUpdateCheckFailure("The update source did not respond in time.");
				return WriteWinGetResult(installation.UpdateTarget!, result);
			}

			bool upstreamOnly = installation.Kind == SeekInstallKind.Unknown;
			var (version, error) = await UpdateSources.LookupVersionAsync(upstreamOnly, httpHandler, timeout.Token).ConfigureAwait(false);
			if (cancellationToken.IsCancellationRequested) return WriteUpdateCheckCanceled();
			if (version is null) return WriteUpdateCheckFailure(error!);

			if (version > currentVersion) {
				var availableVersion = version.ToString(version.Revision == 0 ? 3 : 4);
				if (upstreamOnly) {
					Console.WriteLineInterpolated(
						$"Your version is {CliPalette.Warning}{appVersion}{Color.Default}. GitHub has a newer upstream release, {CliPalette.Success}{availableVersion}{Color.Default}.");
					Console.NewLine(OutputPipe.Out);
					Console.WriteLineInterpolated(
						$"Release details  {Markup.Underline}{CliPalette.Accent}{GitHubReleasesUrl}{Color.Default}{Markup.ResetUnderline}");
				} else {
					Console.WriteLineInterpolated(
						$"Your version {CliPalette.Warning}{appVersion}{Color.Default} is out of date. Version {CliPalette.Success}{availableVersion}{Color.Default} is published on NuGet.org.");
					Console.NewLine(OutputPipe.Out);
					WriteDotNetUpdateCommand(installation);
				}
			} else if (upstreamOnly) {
				Console.WriteLineInterpolated($"No newer upstream release was found on GitHub.");
			} else {
				Console.WriteLineInterpolated($"Your version is up-to-date on NuGet.org.");
			}

			return 0;
		} catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
			return WriteUpdateCheckCanceled();
		} catch (OperationCanceledException) {
			return WriteUpdateCheckFailure("The update source did not respond in time.");
		}
	}

	private static void WriteInstalledVersion(SeekInstallation installation, string version) {
		var installedVia = installation.Kind switch {
			SeekInstallKind.DotNetGlobal => ".NET global tool",
			SeekInstallKind.DotNetToolPath => ".NET tool with a custom install path",
			SeekInstallKind.DotNetLocal => ".NET local tool",
			SeekInstallKind.WinGet => $"WinGet ({installation.UpdateTarget} scope)",
			SeekInstallKind.Homebrew => "Homebrew",
			_ => null
		};

		if (installedVia is null) {
			Console.WriteLineInterpolated(
				$"Seek {version}. {CliPalette.Warning}The install method could not be determined.{Color.Default}");
			if (installation.PayloadPath is { } path) {
				var displayedPath = EscapeDisplayPath(path);
				Console.WriteLineInterpolated($"Running from {CliPalette.Accent}{displayedPath}{Color.Default}");
			}
		} else {
			Console.WriteLineInterpolated($"Seek {version}. Install method: {installedVia}.");
		}
	}

	private static void WriteDotNetUpdateCommand(SeekInstallation installation) {
		if (installation.Kind == SeekInstallKind.DotNetGlobal) {
			Console.WriteLineInterpolated($"Update with {CliPalette.Accent}dotnet tool update --global Seek{Color.Default}");
			return;
		}

		var command = installation.Kind == SeekInstallKind.DotNetLocal
			? "dotnet tool update Seek --local --tool-manifest"
			: "dotnet tool update Seek --tool-path";
		var path = installation.UpdateTarget!;
		var displayedPath = EscapeDisplayPath(path);
		if (!string.Equals(path, displayedPath, StringComparison.Ordinal)) {
			Console.WriteLineInterpolated(
				$"Run {CliPalette.Accent}{command}{Color.Default} with this path as the final argument: {CliPalette.Accent}{displayedPath}{Color.Default}");
			return;
		}

		var quotedPath = OperatingSystem.IsWindows()
			? "'" + path.Replace("'", "''", StringComparison.Ordinal)
				.Replace("‘", "‘‘", StringComparison.Ordinal)
				.Replace("’", "’’", StringComparison.Ordinal) + "'"
			: QuoteUnixShellArgument(path);
		var label = OperatingSystem.IsWindows() ? "Update in PowerShell with" : "Update with";
		Console.WriteLineInterpolated($"{label} {CliPalette.Accent}{command} {quotedPath}{Color.Default}");
	}

	private static int WriteWinGetResult(string scope, UpdateProcessResult result) {
		if (result.Error is { } error) return WriteUpdateCheckFailure(error);

		if (result.ExitCode != 0) {
			int code = WriteUpdateCheckFailure($"WinGet exited with code 0x{result.ExitCode:X8}.");
			WriteWinGetOutput(result.Output, OutputPipe.Error);
			WriteWinGetOutput(result.ErrorOutput, OutputPipe.Error);
			return code;
		}

		WriteWinGetOutput(result.Output, OutputPipe.Out);
		WriteWinGetOutput(result.ErrorOutput, OutputPipe.Error);
		Console.NewLine(OutputPipe.Out);
		Console.WriteLineInterpolated(
			$"If WinGet lists an upgrade, run {CliPalette.Accent}winget upgrade --id {SeekInstallation.WinGetPackageId} --exact --source winget --scope {scope}{Color.Default}");
		return 0;
	}

	private static void WriteWinGetOutput(string? output, OutputPipe pipe) {
		if (string.IsNullOrEmpty(output)) return;

		using var lines = new StringReader(TerminalSequences().Replace(output, string.Empty).Replace('\r', '\n'));
		while (lines.ReadLine() is { } line) {
			var trimmed = line.AsSpan().Trim();
			if (trimmed.IsEmpty || trimmed is ['-' or '\\' or '|' or '/'] || trimmed[0] is '█' or '▒' or '░') continue;

			Console.WriteLineInterpolated(pipe, $"{line}");
		}
	}

	private static int WriteUpdateCheckCanceled() {
		Console.WriteLineInterpolated($"Operation was canceled.");
		return 0;
	}

	private static int WriteUpdateCheckFailure(string reason) {
		Console.WriteLineInterpolated(OutputPipe.Error,
			$"{CliPalette.Danger}Could not check for updates.{Color.Default} {reason}");
		return 1;
	}

	private static string EscapeDisplayPath(string path) =>
		PathControlCharacters().Replace(path, static match => $"\\u{(int)match.Value[0]:X4}");

	private static string QuoteUnixShellArgument(string value) =>
		"'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

	[GeneratedRegex(@"\x1b\][^\x07\x1b]*(?:\x07|\x1b\\)|(?:\x1b\[|\x9b)[0-?]*[ -/]*[@-~]|[\x00-\x08\x0b\x0c\x0e-\x1f\x7f-\x9f]")]
	private static partial Regex TerminalSequences();

	[GeneratedRegex(@"[\p{Cc}\p{Zl}\p{Zp}]")]
	private static partial Regex PathControlCharacters();
}
