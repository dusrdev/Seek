using PrettyConsole;

namespace Seek.Cli;

internal static partial class Commands {
	/// <summary>Install or replace the bundled Seek skill for the current user.</summary>
	/// <param name="cancellationToken"></param>
	public static int InstallSkill(CancellationToken cancellationToken = default) =>
		InstallBundledSkill(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), cancellationToken);

	internal static int InstallBundledSkill(string userProfile, CancellationToken cancellationToken) {
		if (!Path.IsPathFullyQualified(userProfile)) {
			Console.WriteLineInterpolated(OutputPipe.Error,
				$"{Markup.Bold}{CliPalette.Danger}FAIL{Color.Default}{Markup.ResetBold} Could not resolve the current user's home directory for skill installation.");
			return 1;
		}

		var skillDirectory = Path.Combine(userProfile, ".agents", "skills", "seek-file-search");
		var agentsDirectory = Path.Combine(skillDirectory, "agents");
		var markdownPath = Path.Combine(skillDirectory, "SKILL.md");
		var metadataPath = Path.Combine(agentsDirectory, "openai.yaml");

		try {
			cancellationToken.ThrowIfCancellationRequested();
			Directory.CreateDirectory(agentsDirectory);
			WriteSkillFile(markdownPath, BundledSkill.Markdown, cancellationToken);
			WriteSkillFile(metadataPath, BundledSkill.Metadata, cancellationToken);
		} catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
			Console.WriteLineInterpolated(OutputPipe.Error,
				$"{Markup.Bold}{CliPalette.Danger}FAIL{Color.Default}{Markup.ResetBold} Could not install the Seek skill at {CliPalette.Accent}{skillDirectory}{Color.Default}");
			Console.WriteLineInterpolated(OutputPipe.Error, $"  {exception.Message}");
			return 1;
		}

		Console.WriteLineInterpolated(
			$"{Markup.Bold}{CliPalette.Success}OK{Color.Default}{Markup.ResetBold} Installed the Seek skill at {CliPalette.Accent}{skillDirectory}{Color.Default}");
		return 0;
	}

	private static void WriteSkillFile(string path, ReadOnlySpan<byte> contents, CancellationToken cancellationToken) {
		var directory = Path.GetDirectoryName(path)!;
		var temporaryPath = Path.Combine(directory, Path.GetRandomFileName());
		var stream = new FileStream(temporaryPath, new FileStreamOptions {
			Mode = FileMode.CreateNew,
			Access = FileAccess.Write,
			BufferSize = 0
		});
		try {
			using (stream) {
				stream.Write(contents);
			}
			cancellationToken.ThrowIfCancellationRequested();
			File.Move(temporaryPath, path, overwrite: true);
		} finally {
			File.Delete(temporaryPath);
		}
	}
}
