using PrettyConsole;

namespace Seek.Cli;

internal static partial class Commands {
	private static int WriteHomebrewResult(HomebrewQueryResult result) {
		if (result.Error is { } error) return WriteUpdateCheckFailure(error);

		if (result.NewerLinkedVersion is { } linked) {
			Console.WriteLineInterpolated(
				$"This copy is in an older keg. Homebrew has already linked {CliPalette.Success}{linked}{Color.Default}.");
		} else if (result.NewerInstalledVersion is { } installed) {
			Console.WriteLineInterpolated(
				$"This copy is in an older keg. Homebrew already has {CliPalette.Success}{installed}{Color.Default} installed.");
		}

		if (result.AvailableVersion is { } latest) {
			Console.WriteLineInterpolated(
				$"Homebrew's local metadata lists version {CliPalette.Success}{latest}{Color.Default}.");
			if (result.Pinned) {
				Console.WriteLineInterpolated($"Seek is pinned in Homebrew.");
				return 0;
			}

			Console.NewLine(OutputPipe.Out);
			WriteHomebrewCommand("Update with", result.CommandPath, $"upgrade {SeekInstallation.HomebrewFormula}");
			return 0;
		}

		Console.WriteLineInterpolated($"Homebrew's local metadata shows no available upgrade.");
		if (result.Pinned) Console.WriteLineInterpolated($"Seek is pinned in Homebrew.");
		Console.NewLine(OutputPipe.Out);
		WriteHomebrewCommand("Refresh Homebrew's local metadata with", result.CommandPath, "update");
		return 0;
	}

	private static void WriteHomebrewCommand(string label, string? commandPath, string arguments) {
		var command = "brew";
		if (commandPath is not null) {
			var displayedPath = EscapeDisplayPath(commandPath);
			if (displayedPath != commandPath) {
				Console.WriteLineInterpolated(
					$"Run the Homebrew executable at {CliPalette.Accent}{displayedPath}{Color.Default} with arguments {CliPalette.Accent}{arguments}{Color.Default}.");
				return;
			}
			command = QuoteUnixShellArgument(commandPath);
		}
		Console.WriteLineInterpolated($"{label} {CliPalette.Accent}{command} {arguments}{Color.Default}");
	}
}
