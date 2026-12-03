using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

using Microsoft.Win32;

namespace Seek.Cli;

internal enum SeekInstallKind {
	Unknown,
	DotNetGlobal,
	DotNetToolPath,
	DotNetLocal,
	WinGet,
	Homebrew
}

internal readonly record struct WinGetRegistration(string Scope, string? PackageId, string? SourceId, string? Version, string? TargetPath);

internal readonly partial record struct SeekInstallation(SeekInstallKind Kind, string? PayloadPath, string? UpdateTarget) {
	internal const string WinGetPackageId = "dusrdev.Seek";
	private const string WinGetSourceId = "Microsoft.Winget.Source_8wekyb3d8bbwe";
	private const string PackageId = "seek";
	private const string ToolSettingsFileName = "DotnetToolSettings.xml";
	private static StringComparison PathComparison => OperatingSystem.IsWindows()
		? StringComparison.OrdinalIgnoreCase
		: StringComparison.Ordinal;

	internal static SeekInstallation Detect(Version version) {
		var managedPayload = GetManagedPayload();
		var launchPath = managedPayload ?? Environment.ProcessPath;
		var isManaged = managedPayload is not null;
		var winGet = !isManaged && OperatingSystem.IsWindows() ? ReadWinGetRegistrations() : null;
		var rootSetting = Environment.GetEnvironmentVariable("DOTNET_TOOLS_ALLOW_MANIFEST_IN_ROOT");
		var allowRootManifest = string.IsNullOrWhiteSpace(rootSetting)
			? !OperatingSystem.IsWindows()
			: rootSetting is "1" || rootSetting.Equals("true", StringComparison.OrdinalIgnoreCase);
		return Detect(launchPath, version, isManaged, GetDotNetHome(), null, allowRootManifest, winGet);
	}

	internal static SeekInstallation Detect(string? launchPath, Version version, bool isManaged, string? dotNetHome,
		string? workingDirectory, bool allowRootManifest, IEnumerable<WinGetRegistration>? winGetRegistrations) {
		var unknown = new SeekInstallation(SeekInstallKind.Unknown, launchPath, null);

		try {
			var payload = ResolveFile(launchPath);
			if (payload is null) return unknown;

			unknown = unknown with { PayloadPath = payload };
			var dotNetInstall = FindDotNetInstall(payload, version, isManaged, dotNetHome, workingDirectory, allowRootManifest);
			if (isManaged || winGetRegistrations is null) return dotNetInstall ?? unknown;

			var (winGetScope, conflict) = FindWinGetScope(payload, version, winGetRegistrations);
			if (conflict) return unknown;
			if (winGetScope is null) return dotNetInstall ?? unknown;

			return dotNetInstall is null
				? new SeekInstallation(SeekInstallKind.WinGet, payload, winGetScope)
				: unknown;
		} catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
			or SecurityException or JsonException or XmlException or ArgumentException or NotSupportedException) {
			return unknown;
		}
	}

	[UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "Bundled and NativeAOT builds have no separate managed payload and use Environment.ProcessPath.")]
	private static string? GetManagedPayload() {
		var location = typeof(SeekInstallation).Assembly.Location;
		return location.Length == 0 ? null : location;
	}

	private static SeekInstallation? FindDotNetInstall(string payload, Version version, bool isManaged, string? dotNetHome,
		string? workingDirectory, bool allowRootManifest) {
		var payloadDirectory = new FileInfo(payload).Directory;
		var toolsDirectory = payloadDirectory?.Parent?.Parent;
		var packageVersion = toolsDirectory?.Parent;
		var package = packageVersion?.Parent;
		if (payloadDirectory is null || toolsDirectory?.Name != "tools" || package is null
			|| !MatchesVersion(packageVersion?.Name, version)
			|| !(package.Name.Equals(PackageId, StringComparison.OrdinalIgnoreCase)
				|| package.Name.Equals($"seek.{payloadDirectory.Name}", StringComparison.OrdinalIgnoreCase))) {
			return null;
		}

		var settings = Path.Combine(payloadDirectory.FullName, ToolSettingsFileName);
		var runner = isManaged ? "dotnet" : "executable";
		if (!File.Exists(settings) || !SettingsMatchPayload(settings, payload, runner)) return null;

		var versionDirectory = package.Parent;
		var packageDirectory = versionDirectory?.Parent;
		var storeDirectory = packageDirectory?.Parent;
		if (storeDirectory?.Name == ".store" && packageDirectory!.Name.Equals(PackageId, StringComparison.OrdinalIgnoreCase)) {
			var toolRoot = storeDirectory.Parent;
			if (toolRoot is null || !MatchesVersion(versionDirectory!.Name, version)
				|| !AssetsMatchPayload(versionDirectory.FullName, packageVersion!, payload)) {
				return null;
			}

			var globalRoot = dotNetHome is null ? null : ResolveDirectory(Path.Combine(dotNetHome, ".dotnet", "tools"));
			return toolRoot.FullName.Equals(globalRoot, PathComparison)
				? new SeekInstallation(SeekInstallKind.DotNetGlobal, payload, null)
				: new SeekInstallation(SeekInstallKind.DotNetToolPath, payload, toolRoot.FullName);
		}

		var manifest = dotNetHome is not null && LocalCacheMatchesPayload(dotNetHome, payload, version, runner)
			? FindLocalManifest(workingDirectory ?? Environment.CurrentDirectory, version, allowRootManifest)
			: null;
		return manifest is null ? null : new SeekInstallation(SeekInstallKind.DotNetLocal, payload, manifest);
	}

	private static bool SettingsMatchPayload(string settings, string payload, string runner) {
		using var input = File.OpenRead(settings);
		var command = XDocument.Load(input).Root?.Element("Commands")?.Element("Command");
		return string.Equals((string?)command?.Attribute("Name"), PackageId, StringComparison.OrdinalIgnoreCase)
			&& string.Equals((string?)command?.Attribute("EntryPoint"), Path.GetFileName(payload), PathComparison)
			&& string.Equals((string?)command?.Attribute("Runner"), runner, StringComparison.Ordinal);
	}

	private static bool AssetsMatchPayload(string installDirectory, DirectoryInfo packageVersion, string payload) {
		var ridAssets = Path.Combine(installDirectory, "project.assets.ridpackage.json");
		var assets = File.Exists(ridAssets) ? ridAssets : Path.Combine(installDirectory, "project.assets.json");
		using var stream = File.OpenRead(assets);
		using var document = JsonDocument.Parse(stream);
		if (!TryGetProperty(document.RootElement, "targets", JsonValueKind.Object, out var targets)) return false;

		var packageKey = $"{packageVersion.Parent!.Name}/{packageVersion.Name}";
		var assetPath = Path.GetRelativePath(packageVersion.FullName, payload).Replace(Path.DirectorySeparatorChar, '/');
		foreach (var target in targets.EnumerateObject()) {
			if (target.Value.ValueKind != JsonValueKind.Object) continue;
			foreach (var package in target.Value.EnumerateObject()) {
				if (package.Name.Equals(packageKey, StringComparison.OrdinalIgnoreCase)
					&& TryGetProperty(package.Value, "tools", JsonValueKind.Object, out var tools)
					&& tools.TryGetProperty(assetPath, out _)) return true;
			}
		}

		return false;
	}

	private static bool LocalCacheMatchesPayload(string dotNetHome, string payload, Version version, string runner) {
		var cachePath = Path.Combine(dotNetHome, ".dotnet", "toolResolverCache", "1", PackageId);
		if (!File.Exists(cachePath)) return false;

		using var stream = File.OpenRead(cachePath);
		using var document = JsonDocument.Parse(stream);
		if (document.RootElement.ValueKind != JsonValueKind.Array) return false;

		foreach (var entry in document.RootElement.EnumerateArray()) {
			if (MatchesVersion(GetString(entry, "Version"), version)
				&& string.Equals(GetString(entry, "Name"), PackageId, StringComparison.OrdinalIgnoreCase)
				&& string.Equals(GetString(entry, "Runner"), runner, StringComparison.Ordinal)
				&& payload.Equals(ResolveFile(GetString(entry, "PathToExecutable")), PathComparison)) return true;
		}

		return false;
	}

	private static string? FindLocalManifest(string workingDirectory, Version version, bool allowRoot) {
		const string manifestName = "dotnet-tools.json";

		for (var directory = new DirectoryInfo(workingDirectory); directory is not null; directory = directory.Parent) {
			if (directory.Parent is null && !allowRoot) break;

			string[] paths = [
				Path.Combine(directory.FullName, ".config", manifestName),
				Path.Combine(directory.FullName, manifestName)
			];
			foreach (var path in paths) {
				using var document = ReadManifest(path);
				if (document is null) continue;

				var manifest = document.RootElement;
				if (manifest.ValueKind != JsonValueKind.Object
					|| !manifest.TryGetProperty("isRoot", out var isRoot)
					|| isRoot.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;

				if (manifest.TryGetProperty("version", out var schema)
					&& (schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var schemaVersion) || schemaVersion != 1)) return null;

				if (manifest.TryGetProperty("tools", out var tools)) {
					if (tools.ValueKind != JsonValueKind.Object) return null;

					var hasSeek = false;
					foreach (var tool in tools.EnumerateObject()) {
						var isSeekPackage = tool.Name.Equals(PackageId, StringComparison.OrdinalIgnoreCase);
						if (!TryGetProperty(tool.Value, "commands", JsonValueKind.Array, out var commands)) return null;

						var exposesSeek = commands.EnumerateArray().Any(command => command.ValueKind == JsonValueKind.String
							&& string.Equals(command.GetString(), PackageId, StringComparison.OrdinalIgnoreCase));
						if (!isSeekPackage && !exposesSeek) continue;

						if (hasSeek || !isSeekPackage || !exposesSeek || !MatchesVersion(GetString(tool.Value, "version"), version)) return null;

						hasSeek = true;
					}

					if (hasSeek) return path;
				}

				if (isRoot.GetBoolean()) return null;
			}
		}

		return null;
	}

	private static JsonDocument? ReadManifest(string path) {
		try {
			using var stream = File.OpenRead(path);
			return JsonDocument.Parse(stream);
		} catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException) {
			return null;
		}
	}

	[SupportedOSPlatform("windows")]
	private static IEnumerable<WinGetRegistration> ReadWinGetRegistrations() {
		const string registration = $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{WinGetPackageId}_{WinGetSourceId}";
		foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine }) {
			foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 }) {
				using var baseKey = RegistryKey.OpenBaseKey(hive, view);
				using var key = baseKey.OpenSubKey(registration);
				if (key is null) continue;
				yield return new WinGetRegistration(hive == RegistryHive.CurrentUser ? "user" : "machine",
					key.GetValue("WinGetPackageIdentifier") as string, key.GetValue("WinGetSourceIdentifier") as string,
					key.GetValue("DisplayVersion") as string, key.GetValue("TargetFullPath") as string);
			}
		}
	}

	private static (string? Scope, bool Conflict) FindWinGetScope(string payload, Version version, IEnumerable<WinGetRegistration> registrations) {
		string? matchedScope = null;
		foreach (var registration in registrations) {
			if (!string.Equals(registration.PackageId, WinGetPackageId, StringComparison.OrdinalIgnoreCase)
				|| !string.Equals(registration.SourceId, WinGetSourceId, StringComparison.OrdinalIgnoreCase)
				|| !MatchesVersion(registration.Version, version)
				|| !payload.Equals(ResolveFile(registration.TargetPath), PathComparison)) continue;

			if (matchedScope is not null && matchedScope != registration.Scope) return (null, true);
			matchedScope = registration.Scope;
		}

		return (matchedScope, false);
	}

	private static string? GetDotNetHome() {
		var home = Environment.GetEnvironmentVariable("DOTNET_CLI_HOME");
		if (string.IsNullOrEmpty(home)) home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		return Path.IsPathFullyQualified(home) ? home : null;
	}

	private static string? ResolveFile(string? path) {
		if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) || !File.Exists(path)) return null;

		var file = new FileInfo(path);
		file = file.ResolveLinkTarget(returnFinalTarget: true) as FileInfo ?? file;
		var directory = ResolveDirectory(file.DirectoryName);
		return directory is null ? null : Path.Combine(directory, file.Name);
	}

	internal static string? ResolveDirectory(string? path) {
		if (path is null || !Directory.Exists(path)) return null;

		var directory = new DirectoryInfo(path);
		var parts = new Stack<DirectoryInfo>();
		for (var part = directory; part.Parent is not null; part = part.Parent) parts.Push(part);

		var resolved = directory.Root;
		while (parts.TryPop(out var part)) {
			var candidate = new DirectoryInfo(Path.Combine(resolved.FullName, part.Name));
			resolved = candidate.ResolveLinkTarget(returnFinalTarget: true) as DirectoryInfo ?? candidate;
		}

		return Path.TrimEndingDirectorySeparator(resolved.FullName);
	}

	private static bool MatchesVersion(string? candidate, Version version) =>
		UpdateSources.TryParseVersion(candidate, out var parsed) && parsed == version;

	internal static string? GetString(JsonElement element, string name) =>
		TryGetProperty(element, name, JsonValueKind.String, out var value) ? value.GetString() : null;

	internal static bool TryGetProperty(JsonElement element, string name, JsonValueKind kind, out JsonElement value) {
		value = default;
		return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value) && value.ValueKind == kind;
	}
}
