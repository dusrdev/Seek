namespace ConsoleAppFramework;

internal static partial class ConsoleApp {
	internal static string EffectiveVersion => Version ?? DefaultVersion;
}
