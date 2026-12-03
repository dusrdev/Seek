using System.Globalization;
using System.Security;
using System.Text.Json;

namespace Seek.Cli;

internal readonly record struct HomebrewKeg(string CellarPath, string DirectoryVersion);

internal readonly partial record struct SeekInstallation {
	internal const string HomebrewTap = "dusrdev/tap";
	internal const string HomebrewFormula = HomebrewTap + "/seek";

	internal static HomebrewKeg? FindHomebrewKeg(string payload, Version runningVersion) {
		try {
			if (ResolveFile(payload) is not { } resolved || Path.GetFileName(resolved) != PackageId) return null;
			var bin = new FileInfo(resolved).Directory;
			var keg = bin?.Parent;
			var rack = keg?.Parent;
			var cellar = rack?.Parent;
			if (bin?.Name != "bin" || keg is null || rack?.Name != PackageId || cellar?.Name != "Cellar" ||
				!TryParseHomebrewVersion(keg.Name, out var kegVersion, out _) || kegVersion != runningVersion) return null;

			using var stream = File.OpenRead(Path.Combine(keg.FullName, "INSTALL_RECEIPT.json"));
			using var receipt = JsonDocument.Parse(stream);
			if (!TryGetProperty(receipt.RootElement, "source", JsonValueKind.Object, out var source) ||
				GetString(source, "tap") != HomebrewTap || GetString(source, "spec") != "stable" ||
				!TryGetProperty(source, "versions", JsonValueKind.Object, out var versions) ||
				!MatchesVersion(GetString(versions, "stable"), runningVersion)) return null;

			return new(cellar.FullName, keg.Name);
		} catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
			or SecurityException or JsonException or ArgumentException or NotSupportedException) {
			return null;
		}
	}

	internal static bool TryParseHomebrewVersion(ReadOnlySpan<char> value, out Version? version, out int revision) {
		version = null;
		revision = 0;
		int suffix = value.IndexOf('_');
		if (suffix >= 0) {
			if (!int.TryParse(value[(suffix + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out revision) || revision <= 0) return false;
			value = value[..suffix];
		}
		return UpdateSources.TryParseVersion(value, out version);
	}
}
