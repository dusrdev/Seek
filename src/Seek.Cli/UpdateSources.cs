using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Seek.Cli;

internal readonly record struct UpdateProcessResult(int ExitCode, string? Output, string? ErrorOutput, string? Error);

internal static partial class UpdateSources {
	private static readonly SearchValues<char> NumericVersionCharacters = SearchValues.Create("0123456789.");

	internal static async Task<(Version? Version, string? Error)> LookupVersionAsync(
		bool upstreamOnly, HttpMessageHandler? handler, CancellationToken cancellationToken) {
		const string nugetIndex = "https://api.nuget.org/v3-flatcontainer/seek/index.json";
		const string githubRelease = "https://api.github.com/repos/dusrdev/Seek/releases/latest";
		var source = upstreamOnly ? "GitHub" : "NuGet.org";

		try {
			using var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
			if (upstreamOnly) {
				client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Seek", "1.0"));
				client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
			}

			var requestUri = new Uri(upstreamOnly ? githubRelease : nugetIndex, UriKind.Absolute);
			using var response = await client.GetAsync(requestUri,
				HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
			if (!response.IsSuccessStatusCode) return (null, $"{source} returned HTTP {(int)response.StatusCode}.");

			await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
			using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
			var root = document.RootElement;
			var version = root.ValueKind != JsonValueKind.Object ? null
				: upstreamOnly ? GetGitHubVersion(root) : GetNuGetVersion(root);
			return version is null
				? (null, $"{source} did not return valid stable release information.")
				: (version, null);
		} catch (JsonException) {
			return (null, $"{source} returned invalid JSON.");
		} catch (Exception exception) when (exception is HttpRequestException or IOException) {
			if (cancellationToken.IsCancellationRequested) return (null, "The update source did not respond in time.");
			return (null, $"Could not read the release information from {source}.");
		}
	}

	internal static bool TryParseVersion(ReadOnlySpan<char> value, [NotNullWhen(true)] out Version? version) {
		version = null;
		int metadata = value.IndexOf('+');
		if (metadata >= 0) {
			if (!IsVersionLabel(value[(metadata + 1)..])) return false;
			value = value[..metadata];
		}
		if (value.IndexOfAnyExcept(NumericVersionCharacters) >= 0) return false;

		if (value.IndexOf('.') < 0 &&
			int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int major)) {
			version = new Version(major, 0, 0, 0);
			return true;
		}

		if (Version.TryParse(value, out var parsed)) {
			version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision));
			return true;
		}

		return false;
	}

	private static bool IsVersionLabel(ReadOnlySpan<char> value) {
		if (value.IsEmpty || value[0] == '.' || value[^1] == '.' || value.Contains("..", StringComparison.Ordinal)) return false;
		foreach (char character in value) {
			if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '-')) return false;
		}
		return true;
	}

	private static Version? GetNuGetVersion(JsonElement root) {
		if (!root.TryGetProperty("versions", out var versions) || versions.ValueKind != JsonValueKind.Array) return null;

		Version? latest = null;
		foreach (var item in versions.EnumerateArray()) {
			if (item.ValueKind != JsonValueKind.String) return null;

			var value = item.GetString().AsSpan();
			int metadata = value.IndexOf('+');
			var withoutMetadata = metadata < 0 ? value : value[..metadata];
			int prerelease = withoutMetadata.IndexOf('-');
			if (prerelease >= 0) {
				if (!TryParseVersion(withoutMetadata[..prerelease], out _) ||
					!IsVersionLabel(withoutMetadata[(prerelease + 1)..]) ||
					(metadata >= 0 && !IsVersionLabel(value[(metadata + 1)..]))) return null;
				continue;
			}

			if (!TryParseVersion(value, out var version)) return null;
			if (latest is null || version > latest) latest = version;
		}

		return latest;
	}

	private static Version? GetGitHubVersion(JsonElement root) {
		if (!root.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String ||
			!root.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
			!root.TryGetProperty("prerelease", out var prerelease) || prerelease.ValueKind != JsonValueKind.False) return null;

		var value = tag.GetString().AsSpan();
		if (value is ['v' or 'V', ..]) value = value[1..];
		return TryParseVersion(value, out var version) ? version : null;
	}

	internal static Task<UpdateProcessResult> QueryWinGetAsync(
		string scope, CancellationToken cancellationToken) {
		var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		var executable = Path.Combine(localAppData, "Microsoft", "WindowsApps", "winget.exe");
		if (localAppData.Length == 0 || !File.Exists(executable)) {
			return Task.FromResult(new UpdateProcessResult(1, null, null, "The WinGet App Installer alias could not be found."));
		}

		var startInfo = CreateUpdateProcess(executable,
			["list", "--id", SeekInstallation.WinGetPackageId, "--exact", "--source", "winget", "--scope", scope,
				"--upgrade-available", "--disable-interactivity"]);
		return RunUpdateProcessAsync(startInfo, "WinGet", cancellationToken);
	}

	private static ProcessStartInfo CreateUpdateProcess(string executable, ReadOnlySpan<string> arguments) {
		var startInfo = new ProcessStartInfo(executable) {
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};
		foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);
		return startInfo;
	}

	private static async Task<UpdateProcessResult> RunUpdateProcessAsync(ProcessStartInfo startInfo, string source,
		CancellationToken cancellationToken) {
		if (cancellationToken.IsCancellationRequested) return default;
		using var process = new Process { StartInfo = startInfo };
		try {
			if (!process.Start()) return new(1, null, null, $"Could not start {source}.");

			try {
				if (startInfo.RedirectStandardInput) process.StandardInput.Close();
				var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
				var errorOutput = process.StandardError.ReadToEndAsync(cancellationToken);
				await Task.WhenAll(process.WaitForExitAsync(cancellationToken), output, errorOutput)
					.WaitAsync(cancellationToken).ConfigureAwait(false);
				return new(process.ExitCode, await output.ConfigureAwait(false), await errorOutput.ConfigureAwait(false), null);
			} finally {
				StopUpdateProcess(process);
			}
		} catch (Win32Exception exception) {
			var error = OperatingSystem.IsWindows() ? $"Windows error {exception.NativeErrorCode}" : $"error {exception.NativeErrorCode}";
			return new(1, null, null, $"Could not run {source} ({error}).");
		} catch (Exception exception) when (exception is InvalidOperationException or IOException) {
			return new(1, null, null, $"Could not read the {source} result.");
		}
	}

	private static void StopUpdateProcess(Process process) {
		try {
			if (!process.HasExited) process.Kill(entireProcessTree: true);
		} catch (Exception exception) when (exception is InvalidOperationException or Win32Exception) {
			// The process may exit while cancellation is being handled.
		}
	}
}
