using System.Text.Json;

namespace Seek.Cli.Tests;

public sealed class SeekInstallationTests {
	[Test]
	[Arguments(true, true)]
	[Arguments(true, false)]
	[Arguments(false, true)]
	[Arguments(false, false)]
	public async Task DotNetStore_MatchesNativeAndManagedInstallRoots(bool isManaged, bool isGlobal) {
		using var fixture = new InstallationFixture();
		var toolRoot = isGlobal ? Path.Combine(fixture.DotNetHome, ".dotnet", "tools") : fixture.PathUnderRoot("custom tools");
		var payload = fixture.WriteToolStore(toolRoot, isManaged);

		var result = fixture.Detect(payload, isManaged);

		await Assert.That(result.Kind).IsEqualTo(isGlobal ? SeekInstallKind.DotNetGlobal : SeekInstallKind.DotNetToolPath);
		await Assert.That(fixture.MatchesFixturePath(result.PayloadPath, payload)).IsTrue();
		if (isGlobal) {
			await Assert.That(result.UpdateTarget).IsNull();
		} else {
			await Assert.That(fixture.MatchesFixturePath(result.UpdateTarget, toolRoot)).IsTrue();
		}
	}

	[Test]
	public async Task DotNetStore_RejectsAssetsForAnotherEntryPoint() {
		using var fixture = new InstallationFixture();
		var payload = fixture.WriteToolStore(fixture.PathUnderRoot("custom tools"), isManaged: true, assetName: "Different.dll");

		var result = fixture.Detect(payload, isManaged: true);

		await Assert.That(result.Kind).IsEqualTo(SeekInstallKind.Unknown);
		await Assert.That(result.UpdateTarget).IsNull();
	}

	[Test]
	[Arguments(true)]
	[Arguments(false)]
	public async Task LocalTool_MatchesResolverPayloadAndUsesNearestManifest(bool isManaged) {
		using var fixture = new InstallationFixture();
		var payload = fixture.WriteLocalPayload(isManaged);
		fixture.WriteResolverCache(payload, isManaged);
		fixture.WriteManifest(fixture.Project, InstallationFixture.SeekManifest);
		var nestedProject = Path.Combine(fixture.Project, "nested");
		var manifest = fixture.WriteManifest(Path.Combine(nestedProject, ".config"), InstallationFixture.SeekManifest);

		var result = fixture.Detect(payload, isManaged, nestedProject);

		await Assert.That(result.Kind).IsEqualTo(SeekInstallKind.DotNetLocal);
		await Assert.That(result.UpdateTarget).IsEqualTo(manifest);
		await Assert.That(fixture.MatchesFixturePath(result.PayloadPath, payload)).IsTrue();
	}

	[Test]
	public async Task LocalTool_RequiresAnActiveManifest() {
		using var fixture = new InstallationFixture();
		var payload = fixture.WriteLocalPayload(isManaged: false);
		fixture.WriteResolverCache(payload, isManaged: false);

		var result = fixture.Detect(payload);

		await Assert.That(result.Kind).IsEqualTo(SeekInstallKind.Unknown);
		await Assert.That(result.UpdateTarget).IsNull();
	}

	[Test]
	public async Task LocalTool_RejectsConflictingCommandsInNearestManifest() {
		using var fixture = new InstallationFixture();
		var payload = fixture.WriteLocalPayload(isManaged: false);
		fixture.WriteResolverCache(payload, isManaged: false);
		fixture.WriteManifest(fixture.Project, InstallationFixture.SeekManifest);
		var nestedProject = Path.Combine(fixture.Project, "nested");
		fixture.WriteManifest(nestedProject, """
			{"version":1,"isRoot":false,"tools":{
				"seek":{"version":"1.2.3","commands":["Seek"]},
				"another-tool":{"version":"1.2.3","commands":["Seek"]}
			}}
			""");

		var result = fixture.Detect(payload, workingDirectory: nestedProject);

		await Assert.That(result.Kind).IsEqualTo(SeekInstallKind.Unknown);
		await Assert.That(result.UpdateTarget).IsNull();
	}

	[Test]
	public async Task LocalTool_RejectsResolverForDifferentPayload() {
		using var fixture = new InstallationFixture();
		var payload = fixture.WriteLocalPayload(isManaged: true);
		var otherPayload = fixture.WriteFile(fixture.PathUnderRoot("other", "Seek.dll"));
		fixture.WriteResolverCache(otherPayload, isManaged: true);
		fixture.WriteManifest(fixture.Project, InstallationFixture.SeekManifest);

		var result = fixture.Detect(payload, isManaged: true);

		await Assert.That(result.Kind).IsEqualTo(SeekInstallKind.Unknown);
		await Assert.That(result.UpdateTarget).IsNull();
	}

	[Test]
	[Arguments("user", "machine")]
	[Arguments("machine", "user")]
	public async Task WinGet_MatchesRunningTargetAndDeduplicatesScope(string scope, string otherScope) {
		using var fixture = new InstallationFixture();
		var payload = fixture.WriteFile(fixture.PathUnderRoot("custom WinGet path", "seek.exe"));
		var otherPayload = fixture.WriteFile(fixture.PathUnderRoot("other install", "seek.exe"));
		var record = InstallationFixture.Registration(payload, scope);

		var result = fixture.Detect(payload,
			registrations: [record, record, InstallationFixture.Registration(otherPayload, otherScope)]);

		await Assert.That(result.Kind).IsEqualTo(SeekInstallKind.WinGet);
		await Assert.That(result.UpdateTarget).IsEqualTo(scope);
		await Assert.That(fixture.MatchesFixturePath(result.PayloadPath, payload)).IsTrue();
	}

	[Test]
	public async Task WinGet_ResolvesExecutableAliasToRegisteredTarget() {
		using var fixture = new InstallationFixture();
		var payload = fixture.WriteFile(fixture.PathUnderRoot("custom WinGet path", "seek.exe"));
		var aliasDirectory = Directory.CreateDirectory(fixture.PathUnderRoot("links"));
		var alias = Path.Combine(aliasDirectory.FullName, "seek.exe");
		try {
			File.CreateSymbolicLink(alias, payload);
		} catch (IOException exception) when (OperatingSystem.IsWindows() && exception.HResult == unchecked((int)0x80070522)) {
			Skip.Test("This Windows account cannot create symbolic links.");
		}

		var result = fixture.Detect(alias, registrations: [InstallationFixture.Registration(payload, "user")]);

		await Assert.That(result.Kind).IsEqualTo(SeekInstallKind.WinGet);
		await Assert.That(result.UpdateTarget).IsEqualTo("user");
		await Assert.That(fixture.MatchesFixturePath(result.PayloadPath, payload)).IsTrue();
	}

	[Test]
	public async Task WinGet_ConflictingRegistrationsAreUnknown() {
		using var fixture = new InstallationFixture();
		var payload = fixture.WriteFile(fixture.PathUnderRoot("install", "seek.exe"));

		var result = fixture.Detect(payload, registrations: [
			InstallationFixture.Registration(payload, "user"),
			InstallationFixture.Registration(payload, "machine")
		]);

		await Assert.That(result.Kind).IsEqualTo(SeekInstallKind.Unknown);
		await Assert.That(result.UpdateTarget).IsNull();
	}

	[Test]
	public async Task WinGet_StaleOrUnrelatedRegistrationsDoNotClaimCopiedExecutable() {
		using var fixture = new InstallationFixture();
		var installed = fixture.WriteFile(fixture.PathUnderRoot("install", "seek.exe"));
		var copy = fixture.WriteFile(fixture.PathUnderRoot("manual", "seek.exe"));
		File.Copy(installed, copy, overwrite: true);
		var valid = InstallationFixture.Registration(copy, "user");

		var result = fixture.Detect(copy, registrations: [
			InstallationFixture.Registration(installed, "user"),
			valid with { Version = "1.2.2" },
			valid with { PackageId = "another.Seek" },
			valid with { SourceId = "another source" },
			valid with { TargetPath = fixture.PathUnderRoot("uninstalled", "seek.exe") }
		]);

		await Assert.That(result.Kind).IsEqualTo(SeekInstallKind.Unknown);
		await Assert.That(result.UpdateTarget).IsNull();
		await Assert.That(fixture.MatchesFixturePath(result.PayloadPath, copy)).IsTrue();
	}

	private sealed class InstallationFixture : IDisposable {
		private const string PackageVersion = "1.2.3";
		private static readonly Version InstalledVersion = new(1, 2, 3, 0);
		private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("seek install ");

		internal const string SeekManifest = """{"version":1,"isRoot":true,"tools":{"seek":{"version":"1.2.3","commands":["Seek"]}}}""";
		internal string DotNetHome => PathUnderRoot("dotnet home");
		internal string Project => PathUnderRoot("project");

		internal InstallationFixture() => WriteManifest(_root.FullName, """{"version":1,"isRoot":true,"tools":{}}""");

		internal string PathUnderRoot(params string[] segments) => Path.Join(_root.FullName, Path.Combine(segments));

		internal bool MatchesFixturePath(string? actualPath, string expectedPath) {
			var fixtureSuffix = Path.Combine(_root.Name, Path.GetRelativePath(_root.FullName, expectedPath));
			return actualPath?.EndsWith(fixtureSuffix, StringComparison.Ordinal) == true;
		}

		internal string WriteFile(string path, string content = "Seek test executable") {
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.WriteAllText(path, content);
			return path;
		}

		internal string WriteToolStore(string toolRoot, bool isManaged, string? assetName = null) {
			var installDirectory = Path.Combine(toolRoot, ".store", "seek", PackageVersion);
			var (package, framework, rid, entryPoint, runner) = PackageLayout(isManaged);
			var payload = WritePackage(installDirectory, package, framework, rid, entryPoint, runner);
			WriteFile(Path.Combine(installDirectory, "project.assets.ridpackage.json"), $$"""
				{
					"targets": {
						"{{framework}}/{{rid}}": {
							"{{package}}/{{PackageVersion}}": {
								"tools": { "tools/{{framework}}/{{rid}}/{{assetName ?? entryPoint}}": {} }
							}
						}
					}
				}
				""");
			return payload;
		}

		internal string WriteLocalPayload(bool isManaged) {
			var (package, framework, rid, entryPoint, runner) = PackageLayout(isManaged);
			return WritePackage(PathUnderRoot("nuget cache"), package, framework, rid, entryPoint, runner);
		}

		internal void WriteResolverCache(string payload, bool isManaged) {
			var escapedPath = JsonEncodedText.Encode(payload).ToString();
			var (_, _, _, _, runner) = PackageLayout(isManaged);
			WriteFile(Path.Combine(DotNetHome, ".dotnet", "toolResolverCache", "1", "seek"), $$"""
				[{"Version":"{{PackageVersion}}","Name":"Seek","Runner":"{{runner}}","PathToExecutable":"{{escapedPath}}"}]
				""");
		}

		internal string WriteManifest(string directory, string json) =>
			WriteFile(Path.Combine(directory, "dotnet-tools.json"), json);

		internal SeekInstallation Detect(string payload, bool isManaged = false, string? workingDirectory = null,
			WinGetRegistration[]? registrations = null) =>
			SeekInstallation.Detect(payload, InstalledVersion, isManaged, DotNetHome, workingDirectory ?? Project,
				allowRootManifest: false, registrations);

		internal static WinGetRegistration Registration(string payload, string scope) =>
			new(scope, "dusrdev.Seek", "Microsoft.Winget.Source_8wekyb3d8bbwe", PackageVersion, payload);

		public void Dispose() => _root.Delete(recursive: true);

		private string WritePackage(string parent, string package, string framework, string rid, string entryPoint, string runner) {
			var directory = Path.Combine(parent, package, PackageVersion, "tools", framework, rid);
			WriteFile(Path.Combine(directory, "DotnetToolSettings.xml"), $"""
				<DotNetCliTool Version="2"><Commands>
					<Command Name="Seek" EntryPoint="{entryPoint}" Runner="{runner}" />
				</Commands></DotNetCliTool>
				""");
			return WriteFile(Path.Combine(directory, entryPoint));
		}

		private static (string Package, string Framework, string Rid, string EntryPoint, string Runner) PackageLayout(bool isManaged) =>
			isManaged
				? ("seek.any", "net11.0", "any", "Seek.dll", "dotnet")
				: ("seek.osx-arm64", "any", "osx-arm64", "Seek", "executable");
	}
}
