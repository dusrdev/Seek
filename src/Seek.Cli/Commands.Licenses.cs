using System.Text;

using PrettyConsole;

namespace Seek.Cli;

internal static partial class Commands {
	/// <summary>Print bundled third-party license notices.</summary>
	public static int Licenses() {
		WriteLicenseNotice("PrettyConsole", BundledLicenses.PrettyConsole);
		Console.NewLine(OutputPipe.Out);
		WriteLicenseNotice("ConsoleAppFramework", BundledLicenses.ConsoleAppFramework);
		return 0;
	}

	private static void WriteLicenseNotice(string libraryName, ReadOnlySpan<byte> notice) {
		Console.WriteLineInterpolated($"{Markup.Bold}{CliPalette.Accent}{libraryName}:{Markup.Reset}");
		Console.WriteInterpolated($"{Encoding.UTF8.GetString(notice)}");
	}
}
