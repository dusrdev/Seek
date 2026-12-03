using PrettyConsole;

namespace Seek.Cli.Tests;

public sealed class CommandsInstallSkillTests {
	[Test]
	[NotInParallel("ConsoleContext")]
	public async Task InstallBundledSkill_WritesBothFiles() {
		var profile = Directory.CreateTempSubdirectory("seek skill ");
		try {
			var skillDirectory = Path.Combine(profile.FullName, ".agents", "skills", "seek-file-search");
			var install = InvokeInstall(profile.FullName);
			await Assert.That(install.ExitCode).IsEqualTo(0);
			await Assert.That(install.Stdout.Contains("Installed the Seek skill", StringComparison.Ordinal)).IsTrue();
			await Assert.That(install.Stdout.Contains(skillDirectory, StringComparison.Ordinal)).IsTrue();
			await Assert.That(install.Stderr).IsEmpty();

			var markdownPath = Path.Combine(skillDirectory, "SKILL.md");
			var metadataPath = Path.Combine(skillDirectory, "agents", "openai.yaml");
			await Assert.That(BundledSkill.Markdown.SequenceEqual(File.ReadAllBytes(markdownPath))).IsTrue();
			await Assert.That(BundledSkill.Metadata.SequenceEqual(File.ReadAllBytes(metadataPath))).IsTrue();
		} finally {
			profile.Delete(recursive: true);
		}
	}

	[Test]
	[NotInParallel("ConsoleContext")]
	public async Task InstallBundledSkill_ReplacesBundledFilesAndPreservesOtherFiles() {
		var profile = Directory.CreateTempSubdirectory("seek skill ");
		try {
			var skillDirectory = Path.Combine(profile.FullName, ".agents", "skills", "seek-file-search");
			var agentsDirectory = Path.Combine(skillDirectory, "agents");
			Directory.CreateDirectory(agentsDirectory);
			var markdownPath = Path.Combine(skillDirectory, "SKILL.md");
			var metadataPath = Path.Combine(agentsDirectory, "openai.yaml");
			var otherPath = Path.Combine(agentsDirectory, "local.yaml");
			File.WriteAllText(markdownPath, "Locally edited");
			File.WriteAllText(metadataPath, "Locally edited");
			File.WriteAllText(otherPath, "Local settings");

			var replacement = InvokeInstall(profile.FullName);
			await Assert.That(replacement.ExitCode).IsEqualTo(0);
			await Assert.That(replacement.Stderr).IsEmpty();
			await Assert.That(BundledSkill.Markdown.SequenceEqual(File.ReadAllBytes(markdownPath))).IsTrue();
			await Assert.That(BundledSkill.Metadata.SequenceEqual(File.ReadAllBytes(metadataPath))).IsTrue();
			await Assert.That(File.ReadAllText(otherPath)).IsEqualTo("Local settings");
		} finally {
			profile.Delete(recursive: true);
		}
	}

	[Test]
	[NotInParallel("ConsoleContext")]
	public async Task InstallBundledSkill_ReportsFilesystemErrors() {
		var profile = Directory.CreateTempSubdirectory("seek skill ");
		try {
			var skillDirectory = Path.Combine(profile.FullName, ".agents", "skills", "seek-file-search");
			Directory.CreateDirectory(skillDirectory);
			var blockedPath = Path.Combine(skillDirectory, "agents");
			File.WriteAllText(blockedPath, "Blocks metadata directory");

			var result = InvokeInstall(profile.FullName);
			await Assert.That(result.ExitCode).IsEqualTo(1);
			await Assert.That(result.Stdout).IsEmpty();
			await Assert.That(result.Stderr.Contains("Could not install the Seek skill", StringComparison.Ordinal)).IsTrue();
			await Assert.That(result.Stderr.Contains(blockedPath, StringComparison.Ordinal)).IsTrue();
			await Assert.That(File.Exists(Path.Combine(skillDirectory, "SKILL.md"))).IsFalse();
		} finally {
			profile.Delete(recursive: true);
		}
	}

	[Test]
	public async Task InstallBundledSkill_DoesNotCreateFilesWhenAlreadyCanceled() {
		var profile = Directory.CreateTempSubdirectory("seek skill ");
		try {
			var cancellationToken = new CancellationToken(canceled: true);
			await Assert.That(() => { Commands.InstallBundledSkill(profile.FullName, cancellationToken); })
				.Throws<OperationCanceledException>();
			await Assert.That(Directory.Exists(Path.Combine(profile.FullName, ".agents"))).IsFalse();
		} finally {
			profile.Delete(recursive: true);
		}
	}

	private static (int ExitCode, string Stdout, string Stderr) InvokeInstall(string profile) {
		using var stdout = new StringWriter();
		using var stderr = new StringWriter();
		var originalOut = ConsoleContext.Out;
		var originalError = ConsoleContext.Error;
		try {
			ConsoleContext.Out = stdout;
			ConsoleContext.Error = stderr;
			var exitCode = Commands.InstallBundledSkill(profile, CancellationToken.None);
			return (exitCode, stdout.ToString(), stderr.ToString());
		} finally {
			ConsoleContext.Out = originalOut;
			ConsoleContext.Error = originalError;
		}
	}
}
