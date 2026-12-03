using System.Diagnostics;

namespace Seek.Cli.Tests;

public sealed class HomebrewUpdateTests {
	private static readonly Version Current = new(2, 0, 0, 0);

	[Test]
	[Arguments("dusrdev/tap", "2.0.0", "2.0.0", true)]
	[Arguments("dusrdev/tap", "2.0.0", "2.0.0_1", true)]
	[Arguments("other/tap", "2.0.0", "2.0.0", false)]
	[Arguments("dusrdev/tap", "2.0.1", "2.0.0", false)]
	[Arguments("dusrdev/tap", "2.0.0", "2.0.1", false)]
	public async Task ReceiptMatchesExactTapAndKeg(string tap, string receiptVersion, string keg, bool matches) {
		using var fixture = new BrewFixture();
		var payload = fixture.CreateKeg(keg, tap, receiptVersion);
		await Assert.That(SeekInstallation.FindHomebrewKeg(payload, Current).HasValue).IsEqualTo(matches);
		var copied = Path.Combine(fixture.Prefix, "seek");
		File.Copy(payload, copied);
		await Assert.That(SeekInstallation.FindHomebrewKeg(copied, Current).HasValue).IsFalse();
	}

	[Test]
	public async Task LinkAndOptLaunchResolveToSameKeg() {
		if (OperatingSystem.IsWindows()) return;
		using var fixture = new BrewFixture();
		var payload = fixture.CreateKeg("2.0.0");
		Directory.CreateDirectory(Path.Combine(fixture.Prefix, "bin"));
		Directory.CreateDirectory(Path.Combine(fixture.Prefix, "opt"));
		var linked = Path.Combine(fixture.Prefix, "bin", "seek");
		File.CreateSymbolicLink(linked, payload);
		Directory.CreateSymbolicLink(Path.Combine(fixture.Prefix, "opt", "seek"), Path.Combine(fixture.Cellar, "seek", "2.0.0"));
		foreach (var path in new[] { linked, Path.Combine(fixture.Prefix, "opt", "seek", "bin", "seek") }) {
			await Assert.That(SeekInstallation.FindHomebrewKeg(path, Current)?.CellarPath).IsEqualTo(fixture.Cellar);
		}
	}

	[Test]
	[Arguments(true)]
	[Arguments(false)]
	public async Task UsesOnlyBrewThatManagesTheRunningCellar(bool withManagingBrew) {
		if (!(OperatingSystem.IsMacOS() || OperatingSystem.IsLinux())) return;
		using var fixture = new BrewFixture();
		using var unrelated = new BrewFixture();
		var payload = fixture.CreateKeg("2.0.0");
		unrelated.CreateKeg("2.0.0");
		unrelated.CreateBrew();
		if (withManagingBrew) fixture.CreateBrew();
		List<ProcessStartInfo> calls = [];
		var result = await UpdateSources.QueryHomebrewAsync(payload, Current, Path.GetDirectoryName(unrelated.Brew), (start, _) => {
			calls.Add(start);
			string output = start.ArgumentList[0] == "--cellar"
				? (start.FileName == fixture.Brew ? fixture.Cellar : unrelated.Cellar) + "\n"
				: Info("2.0.0", "2.0.0", "2.0.1", 0, outdated: true);
			return Task.FromResult(new UpdateProcessResult(0, output, null, null));
		}, CancellationToken.None);

		await Assert.That(calls.Count).IsEqualTo(withManagingBrew ? 3 : 1);
		await Assert.That(calls[0].FileName).IsEqualTo(unrelated.Brew);
		if (!withManagingBrew) {
			await Assert.That(result.HasValue).IsFalse();
			return;
		}
		await Assert.That(result?.CommandPath).IsEqualTo(fixture.Brew);
		await Assert.That(result?.AvailableVersion).IsEqualTo("2.0.1");
		await Assert.That(calls[2].ArgumentList.SequenceEqual(["info", "--formula", "--json=v2", "dusrdev/tap/seek"])).IsTrue();
		await Assert.That(calls[2].Environment["HOMEBREW_NO_AUTO_UPDATE"]).IsEqualTo("1");
		await Assert.That(calls[2].UseShellExecute).IsFalse();
	}

	[Test]
	public async Task ParsesFormulaRevisionPinAndLinkedKegWithoutConflatingThem() {
		var result = UpdateSources.ParseHomebrewInfo(Info("2.0.0,2.0.0_1", "2.0.0_1", "2.0.0", 2,
			outdated: true, pinned: true), "2.0.0");
		await Assert.That(result?.AvailableVersion).IsEqualTo("2.0.0_2");
		await Assert.That(result?.NewerLinkedVersion).IsEqualTo("2.0.0_1");
		await Assert.That(result?.Pinned is true).IsTrue();

		var current = UpdateSources.ParseHomebrewInfo(Info("2.0.0,2.0.1", "2.0.1", "2.0.1", 0), "2.0.0");
		await Assert.That(current?.AvailableVersion).IsNull();
		await Assert.That(current?.NewerLinkedVersion).IsEqualTo("2.0.1");

		var unlinked = UpdateSources.ParseHomebrewInfo(Info("2.0.0,2.0.2,2.0.1", "", "2.0.2", 0), "2.0.0");
		await Assert.That(unlinked?.NewerLinkedVersion).IsNull();
		await Assert.That(unlinked?.NewerInstalledVersion).IsEqualTo("2.0.2");
	}

	[Test]
	public async Task StaleInventoryFallsBackToUnknownAndMalformedJsonFails() {
		var info = Info("2.0.1", "2.0.1", "2.0.1", 0);
		await Assert.That(UpdateSources.ParseHomebrewInfo(info, "2.0.0").HasValue).IsFalse();
		await Assert.That(UpdateSources.ParseHomebrewInfo(info.Replace("dusrdev/tap", "other/tap", StringComparison.Ordinal), "2.0.1").HasValue).IsFalse();
		await Assert.That(UpdateSources.ParseHomebrewInfo("{", "2.0.0")?.Error).Contains("valid formula information");
	}

	private static string Info(string versions, string linked, string stable, int revision, bool outdated = false, bool pinned = false) {
		var kegs = string.Join(',', versions.Split(',').Select(version => $$"""{"version":"{{version}}"}"""));
		return $$"""
			{"formulae":[{"full_name":"dusrdev/tap/seek","tap":"dusrdev/tap","installed":[{{kegs}}],"linked_keg":"{{linked}}",
			"versions":{"stable":"{{stable}}"},"revision":{{revision}},"outdated":{{(outdated ? "true" : "false")}},"pinned":{{(pinned ? "true" : "false")}}}]}
			""";
	}

	private sealed class BrewFixture : IDisposable {
		private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("seek brew '");
		internal string Prefix => SeekInstallation.ResolveDirectory(_root.FullName)!;
		internal string Cellar => Path.Combine(Prefix, "Cellar");
		internal string Brew => Path.Combine(Prefix, "bin", "brew");

		internal string CreateKeg(string directoryVersion, string tap = "dusrdev/tap", string version = "2.0.0") {
			var keg = Path.Combine(Cellar, "seek", directoryVersion);
			Directory.CreateDirectory(Path.Combine(keg, "bin"));
			var payload = Path.Combine(keg, "bin", "seek");
			File.WriteAllText(payload, "Seek payload");
			File.WriteAllText(Path.Combine(keg, "INSTALL_RECEIPT.json"), $$$$"""
				{"source":{"tap":"{{{{tap}}}}","spec":"stable","versions":{"stable":"{{{{version}}}}"}}}
				""");
			return payload;
		}

		internal void CreateBrew() {
			Directory.CreateDirectory(Path.GetDirectoryName(Brew)!);
			File.WriteAllText(Brew, "Test Homebrew");
			if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(Brew, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		}

		public void Dispose() => _root.Delete(recursive: true);
	}
}
