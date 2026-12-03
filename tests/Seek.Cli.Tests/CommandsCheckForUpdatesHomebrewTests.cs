namespace Seek.Cli.Tests;

public sealed partial class CommandsCheckForUpdatesTests {
	[Test]
	[NotInParallel("ConsoleContext")]
	[Arguments("2.0.1", null, false, "brew upgrade dusrdev/tap/seek")]
	[Arguments("2.0.0_1", null, true, "Seek is pinned in Homebrew.")]
	[Arguments(null, "2.0.1", false, "Homebrew has already linked 2.0.1")]
	[Arguments(null, null, false, "Refresh Homebrew's local metadata with brew update")]
	public async Task HomebrewUsesLocalStatusAndOnlySuggestsApplicableUpgrades(string? available, string? linked,
		bool pinned, string expected) {
		using var http = new ReleaseResponse("{}");
		var result = await InvokeCheckAsync(new(SeekInstallKind.Unknown, "/prefix/Cellar/seek/2.0.0/bin/seek", null), http,
			version: "2.0.0", queryHomebrew: (_, _, _) => Task.FromResult<HomebrewQueryResult?>(new(null, available, linked, pinned, null)));
		await Assert.That(result.Code).IsEqualTo(0);
		await Assert.That(result.Out).Contains("Install method: Homebrew.");
		await Assert.That(result.Out).Contains(expected);
		await Assert.That(result.Out).DoesNotContain("\u001b");
		if (pinned || available is null) await Assert.That(result.Out).DoesNotContain("brew upgrade");
		await Assert.That(result.Error).IsEmpty();
		await Assert.That(http.RequestUri).IsNull();
	}

	[Test]
	[NotInParallel("ConsoleContext")]
	public async Task HomebrewUpgradeQuotesTheManagingExecutable() {
		using var http = new ReleaseResponse("{}");
		var result = await InvokeCheckAsync(new(SeekInstallKind.Unknown, "/prefix/seek", null), http,
			queryHomebrew: (_, _, _) => Task.FromResult<HomebrewQueryResult?>(new("/other brew's/bin/brew", "2.0.1", null, false, null)));
		await Assert.That(result.Out).Contains("'/other brew'\\''s/bin/brew' upgrade dusrdev/tap/seek");
	}

	[Test]
	[NotInParallel("ConsoleContext")]
	public async Task HomebrewQueryFailureGoesToStderrWithoutUsingGitHub() {
		using var http = new ReleaseResponse("{}");
		var result = await InvokeCheckAsync(new(SeekInstallKind.Unknown, "/prefix/seek", null), http,
			queryHomebrew: (_, _, _) => Task.FromResult<HomebrewQueryResult?>(new(null, null, null, false, "Homebrew exited with code 1.")));
		await Assert.That(result.Code).IsEqualTo(1);
		await Assert.That(result.Error).Contains("Homebrew exited with code 1.");
		await Assert.That(result.Out).DoesNotContain("brew upgrade");
		await Assert.That(http.RequestUri).IsNull();
	}

	[Test]
	[NotInParallel("ConsoleContext")]
	[Arguments(true)]
	[Arguments(false)]
	public async Task HomebrewCallerCancellationAndTimeoutKeepTheirExitCodes(bool cancelCaller) {
		using var http = new ReleaseResponse("{}");
		using var cancellation = new CancellationTokenSource();
		var result = await InvokeCheckAsync(new(SeekInstallKind.Unknown, "/prefix/seek", null), http,
			requestTimeout: cancelCaller ? null : TimeSpan.FromMilliseconds(20), cancellationToken: cancellation.Token,
			queryHomebrew: async (_, _, token) => {
				if (cancelCaller) await cancellation.CancelAsync();
				await Task.Delay(Timeout.InfiniteTimeSpan, token);
				return null;
			});
		await Assert.That(result.Code).IsEqualTo(cancelCaller ? 0 : 1);
		if (cancelCaller) {
			await Assert.That(result.Out).Contains("Operation was canceled.");
			await Assert.That(result.Error).IsEmpty();
		} else {
			await Assert.That(result.Error).Contains("did not respond in time");
		}
		await Assert.That(http.RequestUri).IsNull();
	}
}
