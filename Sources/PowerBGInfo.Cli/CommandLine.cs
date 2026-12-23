using System;
using System.Linq;
using ConsoleMonster;
using ConsoleMonster.Commands;
using ConsoleMonster.Widgets;
using DesktopManager;

namespace PowerBGInfo.Cli;

/// <summary>Describes the commands of the tool. Results go to standard output, warnings and errors to standard error.</summary>
internal static class CommandLine {
    public static CommandApp Create() {
        var app = new CommandApp("powerbginfo", "Shows live computer information on the desktop wallpaper.") {
            RenderCommand.Create(), CreateValidate(), CreateTokens(), CreateDoctor()
        };
        app.Details.Add("A line that starts with an option or a .json file runs render.");
        app.IgnoreCase = true;
        // Drawing cannot stop halfway, so Ctrl+C ends the process.
        app.HandleCancelKey = false;
        app.ShellCompletion = true;
        app.UseAssemblyVersion();
        app.ExceptionHandler = (problem, _) => Fail(problem);
        return app;
    }

    internal static int Fail(Exception problem) {
        Console.Error.WriteLine("Error: " + problem.Message);
        return ExitCode.Failure;
    }

    private static Command CreateValidate() {
        var layout = new Argument<string>("layout") { Description = "The JSON layout to check." };
        var strict = new Option<bool>("--strict") { Description = "Exit with 1 when anything is found, for use in a build." };
        var command = new Command("validate", "Checks a layout before you deploy it.") { layout, strict };
        command.Details.Add("Finds misspelled settings and value names, missing images, and text that holds this computer's own name or address instead of a live value. Nothing is rendered.");
        command.Examples.Add(new CommandExample("powerbginfo validate layout.json --strict"));
        command.SetAction(context => {
            var problems = BgInfoConfigurationValidator.Validate(context.GetValue(layout));
            foreach (var problem in problems) Console.WriteLine("Warning: " + problem);
            Console.WriteLine(problems.Count switch {
                0 => "No problems found.",
                1 => "1 problem found.",
                _ => $"{problems.Count} problems found."
            });
            return problems.Count > 0 && context.GetValue(strict) ? ExitCode.Failure : ExitCode.Success;
        });
        return command;
    }

    private static Command CreateTokens() {
        var names = new ListArgument<string>("name") { Description = "Only these values. Leave out for all.", Optional = true };
        names.AcceptOnly(SystemInfoProvider.BuiltinNames.ToArray());
        var command = new Command("tokens", "Lists the live values and what they show on this computer.") { names };
        command.Details.Add("Write a name in double braces to use it in any text of a layout, for example {{HostName}}.");
        command.Examples.Add(new CommandExample("powerbginfo tokens HostName OSName"));
        command.SetAction(context => {
            var chosen = context.GetValue(names);
            var table = new Table().Column("Name").Column("Value on this computer");
            foreach (var name in chosen is { Count: > 0 } ? chosen : SystemInfoProvider.BuiltinNames) {
                table.PlainRow(name, SystemInfoProvider.GetValue(name));
            }
            Terminal.Write(table);
        });
        return command;
    }

    private static Command CreateDoctor() {
        var command = new Command("doctor", "Shows what this desktop supports and which monitors were found.");
        command.SetAction(_ => {
            var capabilities = new PortableDesktopService().GetCapabilities();
            Console.WriteLine($"Desktop backend: {capabilities.BackendId}");
            Console.WriteLine($"Available: {capabilities.IsAvailable}");
            Console.WriteLine($"Wallpaper: {capabilities.CanSetWallpaper}");
            Console.WriteLine($"Per-display images: {capabilities.SupportsPerDisplayWallpaper}");
            Console.WriteLine($"Physical display dimensions: {capabilities.CanEnumerateDisplays}");
            foreach (var monitor in BgInfoMonitorProvider.GetMonitors()) {
                Console.WriteLine($"Monitor {monitor.Index}: {monitor.Width} x {monitor.Height}{(monitor.Primary ? ", primary" : string.Empty)}");
            }
            Console.WriteLine("File rendering: supported without a desktop session");
            Console.WriteLine(capabilities.Message);
        });
        return command;
    }
}
