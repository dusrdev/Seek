using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Text.Json;

namespace Seek.Cli;

internal readonly record struct HomebrewQueryResult(string? CommandPath, string? AvailableVersion,
	string? NewerLinkedVersion, bool Pinned, string? Error, string? NewerInstalledVersion = null);

internal static partial class UpdateSources {
	internal static Task<HomebrewQueryResult?> QueryHomebrewAsync(string payload, Version version, CancellationToken cancellationToken) =>
		QueryHomebrewAsync(payload, version, Environment.GetEnvironmentVariable("PATH"),
			static (startInfo, token) => RunUpdateProcessAsync(startInfo, "Homebrew", token), cancellationToken);

	internal static async Task<HomebrewQueryResult?> QueryHomebrewAsync(string payload, Version version, string? path,
		Func<ProcessStartInfo, CancellationToken, Task<UpdateProcessResult>> run, CancellationToken cancellationToken) {
		if (!(OperatingSystem.IsMacOS() || OperatingSystem.IsLinux()) ||
			SeekInstallation.FindHomebrewKeg(payload, version) is not { } keg) return null;

		string? brewOnPath = FindBrewOnPath(path);
		string? brew = brewOnPath;
		if (!await ManagesCellarAsync(brew, keg.CellarPath, run, cancellationToken).ConfigureAwait(false)) {
			brew = Path.Combine(Path.GetDirectoryName(keg.CellarPath)!, "bin", "brew");
			if (brew == brewOnPath || cancellationToken.IsCancellationRequested ||
				!await ManagesCellarAsync(brew, keg.CellarPath, run, cancellationToken).ConfigureAwait(false)) return null;
		}

		var info = await run(CreateHomebrewProcess(brew!, ["info", "--formula", "--json=v2", SeekInstallation.HomebrewFormula]),
			cancellationToken).ConfigureAwait(false);
		if (info.Error is { } error) return new(null, null, null, false, error);
		if (info.ExitCode != 0) return new(null, null, null, false, $"Homebrew exited with code {info.ExitCode}.");

		var parsed = ParseHomebrewInfo(info.Output, keg.DirectoryVersion);
		return parsed is { } result ? result with { CommandPath = brew == brewOnPath ? null : brew } : null;
	}

	private static string? FindBrewOnPath(string? path) {
		if (path is null) return null;
		foreach (var directory in path.Split(Path.PathSeparator)) {
			try {
				var candidate = Path.GetFullPath(Path.Combine(directory, "brew"));
				if (CanExecuteBrew(candidate)) return candidate;
			} catch (Exception exception) when (exception is ArgumentException or NotSupportedException) {
				// Continue looking when a PATH entry is invalid.
			}
		}
		return null;
	}

	private static bool CanExecuteBrew(string path) {
		const UnixFileMode executable = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
		try {
			return !OperatingSystem.IsWindows() && File.Exists(path) && (File.GetUnixFileMode(path) & executable) != 0;
		} catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException) {
			return false;
		}
	}

	private static async Task<bool> ManagesCellarAsync(string? brew, string cellar,
		Func<ProcessStartInfo, CancellationToken, Task<UpdateProcessResult>> run, CancellationToken cancellationToken) {
		if (brew is null || !CanExecuteBrew(brew) || cancellationToken.IsCancellationRequested) return false;
		var result = await run(CreateHomebrewProcess(brew, ["--cellar"]), cancellationToken).ConfigureAwait(false);
		if (result.Error is not null || result.ExitCode != 0 || result.Output is null) return false;

		try {
			var reportedCellar = result.Output.TrimEnd('\r', '\n');
			return Path.IsPathFullyQualified(reportedCellar) && SeekInstallation.ResolveDirectory(reportedCellar) == cellar;
		} catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
			or SecurityException or ArgumentException or NotSupportedException) {
			return false;
		}
	}

	private static ProcessStartInfo CreateHomebrewProcess(string brew, ReadOnlySpan<string> arguments) {
		var startInfo = CreateUpdateProcess(brew, arguments);
		startInfo.RedirectStandardInput = true;
		startInfo.Environment["HOMEBREW_NO_AUTO_UPDATE"] = "1";
		startInfo.Environment["HOMEBREW_NO_ANALYTICS"] = "1";
		return startInfo;
	}

	internal static HomebrewQueryResult? ParseHomebrewInfo(string? output, string runningKeg) {
		var invalid = new HomebrewQueryResult(null, null, null, false, "Homebrew did not return valid formula information.");
		if (string.IsNullOrWhiteSpace(output)) return invalid;
		try {
			using var document = JsonDocument.Parse(output);
			if (!SeekInstallation.TryGetProperty(document.RootElement, "formulae", JsonValueKind.Array, out var formulae)) return invalid;
			if (formulae.GetArrayLength() == 0) return null;
			if (formulae.GetArrayLength() != 1 || formulae[0].ValueKind != JsonValueKind.Object) return invalid;
			var formula = formulae[0];
			if (SeekInstallation.GetString(formula, "full_name") != SeekInstallation.HomebrewFormula ||
				SeekInstallation.GetString(formula, "tap") != SeekInstallation.HomebrewTap) return null;

			if (!SeekInstallation.TryGetProperty(formula, "installed", JsonValueKind.Array, out var installed)) return invalid;
			var linkedKeg = SeekInstallation.GetString(formula, "linked_keg");
			bool runningFound = false;
			bool linkedFound = false;
			string? newerInstalledVersion = null;
			foreach (var keg in installed.EnumerateArray()) {
				var installedVersion = SeekInstallation.GetString(keg, "version");
				if (installedVersion is null) return invalid;
				runningFound |= installedVersion == runningKeg;
				linkedFound |= installedVersion == linkedKeg;
				if (IsNewerHomebrewKeg(installedVersion, newerInstalledVersion ?? runningKeg)) newerInstalledVersion = installedVersion;
			}
			if (!runningFound) return null;

			if (!formula.TryGetProperty("outdated", out var outdated) || outdated.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
				!formula.TryGetProperty("pinned", out var pinned) || pinned.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return invalid;

			string? availableVersion = null;
			if (outdated.GetBoolean()) {
				if (!SeekInstallation.TryGetProperty(formula, "versions", JsonValueKind.Object, out var versions) ||
					SeekInstallation.GetString(versions, "stable") is not { } stable || !TryParseVersion(stable, out _) ||
					!SeekInstallation.TryGetProperty(formula, "revision", JsonValueKind.Number, out var revision) ||
					!revision.TryGetInt32(out int formulaRevision) || formulaRevision < 0) return invalid;
				availableVersion = formulaRevision == 0 ? stable : $"{stable}_{formulaRevision.ToString(CultureInfo.InvariantCulture)}";
			}

			var newerLinkedVersion = linkedFound && IsNewerHomebrewKeg(linkedKeg, runningKeg) ? linkedKeg : null;
			return new(null, availableVersion, newerLinkedVersion, pinned.GetBoolean(), null, newerInstalledVersion);
		} catch (JsonException) {
			return invalid;
		}
	}

	private static bool IsNewerHomebrewKeg(string? candidate, string runningKeg) =>
		SeekInstallation.TryParseHomebrewVersion(candidate, out var linked, out int linkedRevision) &&
		SeekInstallation.TryParseHomebrewVersion(runningKeg, out var running, out int runningRevision) &&
		(linked > running || (linked == running && linkedRevision > runningRevision));
}
