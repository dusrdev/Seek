using PrettyConsole;

namespace Seek.Cli.Tests;

public sealed class CommandsSearchTests {
    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_DefaultType_WritesMatchingFilesAndDirectories(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var directoryPath = Path.Combine(sandbox.RootPath, "logs");
        var filePath = Path.Combine(directoryPath, "alpha.log");
        Directory.CreateDirectory(directoryPath);
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "log",
            root: sandbox.RootPath,
            noHighlight: true,
            cancellationToken: cancellationToken);

        var lines = SplitNewlineRecords(stdout);

        await Assert.That(exitCode).IsEqualTo(0);
        await AssertSamePaths(lines, ["logs", Path.Combine("logs", "alpha.log")]);
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_AllFlag_IncludesHiddenAndSystemEntries(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var hiddenFile = Path.Combine(sandbox.RootPath, ".alpha.log");
        await File.WriteAllTextAsync(hiddenFile, "alpha", cancellationToken);

        List<string> expected = [".alpha.log"];
        if (OperatingSystem.IsWindows()) {
            File.SetAttributes(hiddenFile, FileAttributes.Hidden);
            var systemFile = Path.Combine(sandbox.RootPath, "alpha.sys");
            await File.WriteAllTextAsync(systemFile, "alpha", cancellationToken);
            File.SetAttributes(systemFile, FileAttributes.System);
            expected.Add("alpha.sys");
        }

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha",
            root: sandbox.RootPath,
            noHighlight: true,
            all: true,
            cancellationToken: cancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await AssertSamePaths(SplitNewlineRecords(stdout), expected);
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_NoHighlight_WritesPlainPathsWithoutEscapeSequences(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var filePath = Path.Combine(sandbox.RootPath, "alpha.log");
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha",
            root: sandbox.RootPath,
            noHighlight: true,
            cancellationToken: cancellationToken);

        var lines = stdout
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout.Contains('\u001b', StringComparison.Ordinal)).IsFalse();
        await Assert.That(lines.Length).IsEqualTo(1);
        await Assert.That(lines[0]).IsEqualTo("alpha.log");
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_FilesFlag_ReturnsOnlyFiles(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var matchingDirectory = Path.Combine(sandbox.RootPath, "alpha-dir");
        var nestedDirectory = Path.Combine(sandbox.RootPath, "container");
        var filePath = Path.Combine(nestedDirectory, "alpha.log");
        Directory.CreateDirectory(matchingDirectory);
        Directory.CreateDirectory(nestedDirectory);
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha",
            root: sandbox.RootPath,
            files: true,
            noHighlight: true,
            cancellationToken: cancellationToken);

        var lines = SplitNewlineRecords(stdout);

        await Assert.That(exitCode).IsEqualTo(0);
        await AssertSamePaths(lines, [Path.Combine("container", "alpha.log")]);
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_DirectoriesFlag_ReturnsOnlyDirectories(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var matchingDirectory = Path.Combine(sandbox.RootPath, "alpha-dir");
        var filePath = Path.Combine(sandbox.RootPath, "alpha.log");
        Directory.CreateDirectory(matchingDirectory);
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha",
            root: sandbox.RootPath,
            directories: true,
            noHighlight: true,
            cancellationToken: cancellationToken);

        var lines = SplitNewlineRecords(stdout);

        await Assert.That(exitCode).IsEqualTo(0);
        await AssertSamePaths(lines, ["alpha-dir"]);
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_DirectoriesFlag_DoesNotEmitMatchingRootPath(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create("alpha-root");
        Directory.CreateDirectory(Path.Combine(sandbox.RootPath, "child"));

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: @"^\.$",
            root: sandbox.RootPath,
            regex: true,
            directories: true,
            noHighlight: true,
            cancellationToken: cancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(SplitNewlineRecords(stdout)).IsEmpty();
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_EmptyQuery_WritesAllMatches(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var directoryPath = Path.Combine(sandbox.RootPath, "logs");
        var nestedFilePath = Path.Combine(directoryPath, "alpha.log");
        var rootFilePath = Path.Combine(sandbox.RootPath, "beta.txt");
        Directory.CreateDirectory(directoryPath);
        await File.WriteAllTextAsync(nestedFilePath, "alpha", cancellationToken);
        await File.WriteAllTextAsync(rootFilePath, "beta", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: string.Empty,
            root: sandbox.RootPath,
            noHighlight: true,
            cancellationToken: cancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await AssertSamePaths(SplitNewlineRecords(stdout), ["beta.txt", "logs", Path.Combine("logs", "alpha.log")]);
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_Null_WritesPlainPathsWithNullTerminators(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var filePath = Path.Combine(sandbox.RootPath, "alpha.log");
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha",
            root: sandbox.RootPath,
            @null: true,
            cancellationToken: cancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout.Contains('\u001b', StringComparison.Ordinal)).IsFalse();
        await Assert.That(stdout).IsEqualTo($"{filePath}\0");
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_DirectoriesFlag_ComposesWithNoHighlight(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var matchingDirectory = Path.Combine(sandbox.RootPath, "alpha-dir");
        var filePath = Path.Combine(sandbox.RootPath, "alpha.log");
        Directory.CreateDirectory(matchingDirectory);
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha",
            root: sandbox.RootPath,
            directories: true,
            noHighlight: true,
            cancellationToken: cancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout.Contains('\u001b', StringComparison.Ordinal)).IsFalse();
        await AssertSamePaths(SplitNewlineRecords(stdout), ["alpha-dir"]);
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_FilesFlag_ComposesWithNull(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var matchingDirectory = Path.Combine(sandbox.RootPath, "alpha-dir");
        var filePath = Path.Combine(sandbox.RootPath, "alpha.log");
        Directory.CreateDirectory(matchingDirectory);
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha",
            root: sandbox.RootPath,
            files: true,
            @null: true,
            cancellationToken: cancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout.Contains('\u001b', StringComparison.Ordinal)).IsFalse();
        await AssertSamePaths(SplitNullRecords(stdout), [filePath]);
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_FilesAndDirectoriesFlagsTogether_ReturnCombinedResults(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var directoryPath = Path.Combine(sandbox.RootPath, "logs");
        var filePath = Path.Combine(directoryPath, "alpha.log");
        Directory.CreateDirectory(directoryPath);
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "log",
            root: sandbox.RootPath,
            files: true,
            directories: true,
            noHighlight: true,
            cancellationToken: cancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await AssertSamePaths(SplitNewlineRecords(stdout), ["logs", Path.Combine("logs", "alpha.log")]);
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_Null_PreservesSpacesInPaths(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var filePath = Path.Combine(sandbox.RootPath, "alpha report.log");
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha report",
            root: sandbox.RootPath,
            @null: true,
            cancellationToken: cancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).IsEqualTo($"{filePath}\0");
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_AbsoluteFlag_WritesAbsolutePaths(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var filePath = Path.Combine(sandbox.RootPath, "alpha.log");
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha",
            root: sandbox.RootPath,
            noHighlight: true,
            absolute: true,
            cancellationToken: cancellationToken);

        var lines = SplitNewlineRecords(stdout);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(lines.Length).IsEqualTo(1);
        await Assert.That(lines[0]).IsEqualTo(filePath);
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_Null_IgnoresHighlightRendering(CancellationToken cancellationToken) {
        using var sandbox = Sandbox.Create();
        var filePath = Path.Combine(sandbox.RootPath, "alpha.log");
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha",
            root: sandbox.RootPath,
            @null: true,
            cancellationToken: cancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout.Contains('\u001b', StringComparison.Ordinal)).IsFalse();
        await Assert.That(stdout).IsEqualTo($"{filePath}\0");
    }

    [Test]
    [NotInParallel("ConsoleContext")]
    public async Task SearchAsync_Null_UsesNullTerminatorsForUnixNewlinePaths(CancellationToken cancellationToken) {
        if (OperatingSystem.IsWindows()) {
            return;
        }

        using var sandbox = Sandbox.Create();
        var filePath = Path.Combine(sandbox.RootPath, "line\nbreak-alpha.log");
        await File.WriteAllTextAsync(filePath, "alpha", cancellationToken);

        var (exitCode, stdout) = await InvokeSearchAsync(
            query: "alpha",
            root: sandbox.RootPath,
            @null: true,
            cancellationToken: cancellationToken);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stdout).IsEqualTo($"{filePath}\0");
    }

    private sealed class Sandbox : IDisposable {
        private Sandbox(string rootPath) {
            RootPath = rootPath;
        }

        public string RootPath { get; }

        public static Sandbox Create(string? suffix = null) {
            var suffixSegment = string.IsNullOrWhiteSpace(suffix) ? string.Empty : $"-{suffix}";
            var rootPath = Path.Combine(Path.GetTempPath(), $"seek-cli-tests-{Guid.NewGuid():N}{suffixSegment}");
            Directory.CreateDirectory(rootPath);
            return new Sandbox(rootPath);
        }

        public void Dispose() {
            if (Directory.Exists(RootPath)) {
                Directory.Delete(RootPath, recursive: true);
            }
        }
    }

    private static async Task<(int ExitCode, string Stdout)> InvokeSearchAsync(
        string query,
        string root,
        bool regex = false,
        bool noHighlight = false,
        bool @null = false,
        bool files = false,
        bool directories = false,
        bool absolute = false,
        bool all = false,
        CancellationToken cancellationToken = default) {
        var output = new StringWriter();
        var originalOut = ConsoleContext.Out;

        try {
            ConsoleContext.Out = output;

            var exitCode = await Commands.SearchAsync(
                new SearchParameters(
                    Query: query,
                    Regex: regex,
                    CaseSensitive: false,
                    Hidden: false,
                    System: false,
                    All: all,
                    Files: files,
                    Directories: directories,
                    Root: root),
                plain: noHighlight,
                absolute: absolute,
                @null: @null,
                cancellationToken);

            return (exitCode, output.ToString());
        } finally {
            ConsoleContext.Out = originalOut;
        }
    }

    private static string[] SplitNewlineRecords(string stdout) {
        return stdout.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static string[] SplitNullRecords(string stdout) {
        return stdout.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    private static async Task AssertSamePaths(IEnumerable<string> actual, IEnumerable<string> expected) {
        var actualPaths = actual.Order(StringComparer.Ordinal).ToArray();
        var expectedPaths = expected.Order(StringComparer.Ordinal).ToArray();

        await Assert.That(actualPaths.Length).IsEqualTo(expectedPaths.Length);
        for (var i = 0; i < actualPaths.Length; i++) {
            await Assert.That(actualPaths[i]).IsEqualTo(expectedPaths[i]);
        }
    }
}
