using ConsoleAppFramework;

using Seek.Cli;

var app = ConsoleApp.Create();
app.UseFilter<GlobalExceptionHandler>();
app.Add("", Commands.SearchAsync);
app.Add("delete", Commands.DeleteAsync);
app.Add("check-for-updates", Commands.CheckForUpdatesAsync);

await app.RunAsync(args);
