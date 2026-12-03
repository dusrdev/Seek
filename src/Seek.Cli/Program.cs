using ConsoleAppFramework;

using Seek.Cli;

var app = ConsoleApp.Create();

app.ConfigureGeneration(static options => {
	options.Help.CommandOrder = CommandHelpOrder.Registration;
});

app.UseFilter<GlobalExceptionHandler>();

app.Add("", Commands.SearchAsync);
app.Add("delete", Commands.DeleteAsync);
app.Add("check-for-updates", Commands.CheckForUpdatesAsync);
app.Add("install-skill", Commands.InstallSkill);
app.Add("--licenses", Commands.Licenses);

await app.RunAsync(args);
