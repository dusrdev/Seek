using System.Net;

using PrettyConsole;

namespace Seek.Cli.Tests;

public sealed partial class CommandsCheckForUpdatesTests {
	[Test]
	public async Task Program_RegistersCheckForUpdatesCommand(CancellationToken cancellationToken) {
		var programContents = await ReadProgramContentsAsync(cancellationToken);

		await Assert.That(programContents.Contains(
			"""app.Add("check-for-updates", Commands.CheckForUpdatesAsync);""",
			StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	[Arguments(nameof(SeekInstallKind.DotNetGlobal), "dotnet tool update --global Seek")]
	[Arguments(nameof(SeekInstallKind.DotNetToolPath), "dotnet tool update Seek --tool-path")]
	[Arguments(nameof(SeekInstallKind.DotNetLocal), "dotnet tool update Seek --local --tool-manifest")]
	[NotInParallel("ConsoleContext")]
	public async Task DotNetInstall_SelectsLatestStableVersionAndPrintsScopedCommand(string kind, string command) {
		using var http = new ReleaseResponse("""{"versions":["1.10.0.0","1.9.9","1.2.1","8.0.0-rc.1"]}""");
		var target = Path.Combine(Path.GetTempPath(), "seek tools 'quoted' ; $name");
		var result = await InvokeCheckAsync(new(Enum.Parse<SeekInstallKind>(kind), null, target), http);
		var expected = kind == nameof(SeekInstallKind.DotNetGlobal) ? command
			: $"{command} '{(OperatingSystem.IsWindows() ? target.Replace("'", "''") : target.Replace("'", "'\\''"))}'";

		await Assert.That(http.RequestUri?.AbsoluteUri).IsEqualTo("https://api.nuget.org/v3-flatcontainer/seek/index.json");
		await Assert.That(result.Code).IsEqualTo(0);
		await Assert.That(result.Out).Contains("Version 1.10.0 is published on NuGet.org.");
		await Assert.That(result.Out).Contains(expected);
		await Assert.That(result.Out).DoesNotContain("8.0.0");
		await Assert.That(result.Out).DoesNotContain("winget upgrade");
		await Assert.That(result.Out).DoesNotContain("\u001b");
		await Assert.That(result.Error).IsEmpty();
	}

	[Test]
	[Arguments("""{"versions":["1.2.3.0+build.1","1.2.4-preview.1"]}""")]
	[Arguments("""{"versions":["1.2.2","1.2.4-preview.1"]}""")]
	[NotInParallel("ConsoleContext")]
	public async Task DotNetInstall_EqualOrOlderStableVersionNeedsNoUpdate(string payload) {
		using var http = new ReleaseResponse(payload);
		var result = await InvokeCheckAsync(new(SeekInstallKind.DotNetGlobal, null, null), http);

		await Assert.That(result.Code).IsEqualTo(0);
		await Assert.That(result.Out).Contains("Your version is up-to-date on NuGet.org.");
		await Assert.That(result.Out).DoesNotContain("dotnet tool update");
		await Assert.That(result.Error).IsEmpty();
	}

	[Test]
	[Arguments("v1.2.4", "GitHub has a newer upstream release, 1.2.4.")]
	[Arguments("1.2.3", "No newer upstream release was found on GitHub.")]
	[Arguments("1.2.2", "No newer upstream release was found on GitHub.")]
	[NotInParallel("ConsoleContext")]
	public async Task UnknownInstall_ReportsOnlyGitHubReleaseInformation(string tag, string status) {
		using var http = new ReleaseResponse($$"""{"tag_name":"{{tag}}","draft":false,"prerelease":false}""");
		var path = Path.Combine(Path.GetTempPath(), "unmanaged", "Seek");
		var result = await InvokeCheckAsync(new(SeekInstallKind.Unknown, path, null), http);

		await Assert.That(http.RequestUri?.AbsoluteUri).IsEqualTo("https://api.github.com/repos/dusrdev/Seek/releases/latest");
		await Assert.That(http.UserAgent).IsNotNull();
		await Assert.That(result.Code).IsEqualTo(0);
		await Assert.That(result.Out).Contains("The install method could not be determined.");
		await Assert.That(result.Out).Contains(path);
		await Assert.That(result.Out).Contains(status);
		await Assert.That(result.Out).DoesNotContain("dotnet tool update");
		await Assert.That(result.Out).DoesNotContain("winget upgrade");
		await Assert.That(result.Error).IsEmpty();
	}

	[Test]
	[Arguments(false, HttpStatusCode.OK, "{", "NuGet.org returned invalid JSON.")]
	[Arguments(false, HttpStatusCode.OK, """{"versions":[4]}""", "NuGet.org did not return valid stable release information.")]
	[Arguments(false, HttpStatusCode.OK, """{"versions":["1.2.4-rc.1"]}""", "NuGet.org did not return valid stable release information.")]
	[Arguments(true, HttpStatusCode.OK, """{"tag_name":"v1.2.4","draft":false,"prerelease":true}""", "GitHub did not return valid stable release information.")]
	[Arguments(true, HttpStatusCode.OK, """{"tag_name":"latest","draft":false,"prerelease":false}""", "GitHub did not return valid stable release information.")]
	[Arguments(true, HttpStatusCode.ServiceUnavailable, "", "GitHub returned HTTP 503.")]
	[Arguments(false, HttpStatusCode.NotFound, "", "NuGet.org returned HTTP 404.")]
	[NotInParallel("ConsoleContext")]
	public async Task ReleaseSource_BadResponseReportsFailureOnStderr(bool unknown, HttpStatusCode status, string payload, string reason) {
		using var http = new ReleaseResponse(payload, status);
		var kind = unknown ? SeekInstallKind.Unknown : SeekInstallKind.DotNetGlobal;
		var result = await InvokeCheckAsync(new(kind, null, null), http);

		await Assert.That(result.Code).IsEqualTo(1);
		await Assert.That(result.Error).Contains("Could not check for updates.");
		await Assert.That(result.Error).Contains(reason);
		await Assert.That(result.Out).DoesNotContain("up-to-date");
		await Assert.That(result.Out).DoesNotContain("No newer upstream release");
	}

	[Test]
	[NotInParallel("ConsoleContext")]
	public async Task InvalidInstalledVersion_FailsWithoutContactingReleaseSource() {
		using var http = new ReleaseResponse("{}");
		var result = await InvokeCheckAsync(default, http, version: "invalid");

		await Assert.That(result.Code).IsEqualTo(1);
		await Assert.That(result.Out).IsEmpty();
		await Assert.That(result.Error).Contains("Seek reported an invalid installed version.");
		await Assert.That(http.RequestUri).IsNull();
	}

	[Test]
	[Arguments("user", "\r-\r▒▒▒ 1%\n\u001b[32mSeek  1.2.3  1.2.4\u001b[0m", "Seek  1.2.3  1.2.4")]
	[Arguments("machine", "No installed package found matching input criteria.", "No installed package found matching input criteria.")]
	[Arguments("machine", "", null)]
	[NotInParallel("ConsoleContext")]
	public async Task WinGet_CompletedQueryShowsResultAndConditionalGuidance(string scope, string output, string? expected) {
		using var http = new ReleaseResponse("{}");
		string? queriedScope = null;
		var result = await InvokeCheckAsync(new(SeekInstallKind.WinGet, null, scope), http, (actualScope, _) => {
			queriedScope = actualScope;
			return Task.FromResult(new UpdateProcessResult(0, output, null, null));
		});

		await Assert.That(queriedScope).IsEqualTo(scope);
		await Assert.That(http.RequestUri).IsNull();
		await Assert.That(result.Code).IsEqualTo(0);
		await Assert.That(result.Out).Contains($"Install method: WinGet ({scope} scope).");
		if (expected is not null) {
			await Assert.That(result.Out).Contains(expected);
		}
		await Assert.That(result.Out).Contains($"If WinGet lists an upgrade, run winget upgrade --id dusrdev.Seek --exact --source winget --scope {scope}");
		await Assert.That(result.Out).DoesNotContain("1%");
		await Assert.That(result.Out).DoesNotContain("\u001b");
		await Assert.That(result.Error).IsEmpty();
	}

	[Test]
	[NotInParallel("ConsoleContext")]
	public async Task WinGet_QueryFailureKeepsClientDetailsOnStderr() {
		using var http = new ReleaseResponse("{}");
		var result = await InvokeCheckAsync(new(SeekInstallKind.WinGet, null, "user"), http,
			static (_, _) => Task.FromResult(new UpdateProcessResult(unchecked((int)0x8A150012), "No sources match.", "Source unavailable.", null)));

		await Assert.That(result.Code).IsEqualTo(1);
		await Assert.That(result.Error).Contains("WinGet exited with code 0x8A150012.");
		await Assert.That(result.Error).Contains("No sources match.");
		await Assert.That(result.Error).Contains("Source unavailable.");
		await Assert.That(result.Out).DoesNotContain("No sources match.");
		await Assert.That(result.Out).DoesNotContain("winget upgrade");
		await Assert.That(http.RequestUri).IsNull();
	}

	[Test]
	[NotInParallel("ConsoleContext")]
	public async Task WinGet_ClientUnavailableDoesNotUseAnotherChannel() {
		using var http = new ReleaseResponse("{}");
		var result = await InvokeCheckAsync(new(SeekInstallKind.WinGet, null, "user"), http,
			static (_, _) => Task.FromResult(new UpdateProcessResult(1, null, null, "The WinGet App Installer alias could not be found.")));

		await Assert.That(result.Code).IsEqualTo(1);
		await Assert.That(result.Error).Contains("The WinGet App Installer alias could not be found.");
		await Assert.That(result.Out).DoesNotContain("winget upgrade");
		await Assert.That(http.RequestUri).IsNull();
	}

	[Test]
	[NotInParallel("ConsoleContext")]
	public async Task WinGet_DeadlineReturnsFailure() {
		using var http = new ReleaseResponse("{}");
		var result = await InvokeCheckAsync(new(SeekInstallKind.WinGet, null, "user"), http, async (_, token) => {
			await Task.Delay(Timeout.InfiniteTimeSpan, token).WaitAsync(TimeSpan.FromSeconds(5));
			return default;
		}, requestTimeout: TimeSpan.FromMilliseconds(10));

		await Assert.That(result.Code).IsEqualTo(1);
		await Assert.That(result.Error).Contains("The update source did not respond in time.");
		await Assert.That(result.Out).DoesNotContain("winget upgrade");
	}

	[Test]
	[NotInParallel("ConsoleContext")]
	public async Task WinGet_CallerCancellationReturnsSuccessWithCancellationMessage() {
		using var http = new ReleaseResponse("{}");
		using var cancellation = new CancellationTokenSource();
		var result = await InvokeCheckAsync(new(SeekInstallKind.WinGet, null, "user"), http, async (_, token) => {
			await cancellation.CancelAsync();
			await Task.Delay(Timeout.InfiniteTimeSpan, token);
			return default;
		}, cancellationToken: cancellation.Token);

		await Assert.That(result.Code).IsEqualTo(0);
		await Assert.That(result.Out).Contains("Operation was canceled.");
		await Assert.That(result.Out).DoesNotContain("winget upgrade");
		await Assert.That(result.Error).IsEmpty();
	}

	private static async Task<(int Code, string Out, string Error)> InvokeCheckAsync(
		SeekInstallation installation,
		HttpMessageHandler handler,
		Func<string, CancellationToken, Task<UpdateProcessResult>>? query = null,
		string version = "1.2.3",
		TimeSpan? requestTimeout = null,
		CancellationToken cancellationToken = default,
		Func<string, Version, CancellationToken, Task<HomebrewQueryResult?>>? queryHomebrew = null) {
		using var stdout = new StringWriter();
		using var stderr = new StringWriter();
		var originalOut = ConsoleContext.Out;
		var originalError = ConsoleContext.Error;
		try {
			ConsoleContext.Out = stdout;
			ConsoleContext.Error = stderr;
			int code = await Commands.RunUpdateCheckAsync(version, _ => installation,
				query ?? ((_, _) => throw new InvalidOperationException("The command unexpectedly queried WinGet.")),
				queryHomebrew ?? ((_, _, _) => Task.FromResult<HomebrewQueryResult?>(null)),
				handler, requestTimeout ?? TimeSpan.FromSeconds(10), cancellationToken);
			return (code, stdout.ToString(), stderr.ToString());
		} finally {
			ConsoleContext.Out = originalOut;
			ConsoleContext.Error = originalError;
		}
	}

	private sealed class ReleaseResponse(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler {
		public Uri? RequestUri { get; private set; }
		public string? UserAgent { get; private set; }

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			RequestUri = request.RequestUri;
			UserAgent = request.Headers.UserAgent.ToString();
			return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
		}
	}

	private static Task<string> ReadProgramContentsAsync(CancellationToken cancellationToken) =>
		File.ReadAllTextAsync(
			Path.Combine(FindRepositoryRoot(), "src", "Seek.Cli", "Program.cs"),
			cancellationToken);

	private static string FindRepositoryRoot() {
		for (var current = new DirectoryInfo(AppContext.BaseDirectory); current is not null; current = current.Parent) {
			var programPath = Path.Combine(current.FullName, "src", "Seek.Cli", "Program.cs");
			if (File.Exists(programPath)) {
				return current.FullName;
			}
		}

		throw new DirectoryNotFoundException("Could not locate the repository root from the test output directory.");
	}
}
