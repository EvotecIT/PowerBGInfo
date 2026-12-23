using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ConsoleMonster.Commands;

namespace PowerBGInfo.Cli;

/// <summary>The render command: draws a layout and applies it.</summary>
internal sealed class RenderCommand {
    private readonly Argument<string> _layout = new("layout") { Description = "The JSON layout to render.", Optional = true };
    private readonly Option<string> _config = new("--config", "-c") { Description = "The JSON layout, as an option.", ValueName = "file", Group = "Layout" };
    private readonly Option<string> _script = new("--script", "-s") { Description = "A PowerShell script that returns the layout.", ValueName = "file", Group = "Layout" };
    private readonly Option<string> _powerShell = new("--pwsh") { Description = "The PowerShell to run the script with.", ValueName = "file", Group = "Layout" };
    private readonly Option<string> _module = new("--module") { Description = "The PowerBGInfo module to import before the script.", ValueName = "file", Group = "Layout" };
    private readonly Option<TimeSpan> _scriptTimeout = new Option<TimeSpan>("--script-timeout") {
        Description = "How long the script may run, in seconds or as 2m.", DefaultValue = TimeSpan.FromMinutes(2), DefaultText = "2m", Group = "Layout",
        Parser = ParseTimeout
    };
    private readonly Option<int> _monitor = new("--monitor", "-m") { Description = "The monitor to render for.", ValueName = "index", Group = "Desktop" };
    private readonly Option<bool> _allMonitors = new("--all-monitors") { Description = "Render one image per monitor.", Group = "Desktop" };
    private readonly Option<BgInfoTarget> _target = new("--target") { Description = "Where the image goes.", Group = "Desktop" };
    private readonly Option<bool> _noApply = new("--no-apply") { Description = "Only write the image. Same as --target file.", Group = "Desktop" };
    private readonly Option<bool> _noSlideshow = new("--disable-wallpaper-slideshow") { Description = "Replace a running Windows slideshow with one image.", Group = "Desktop" };
    private readonly Option<string> _output = new("--output", "-o") { Description = "The image file name.", ValueName = "file", Group = "Files" };
    private readonly Option<string> _directory = new("--directory", "-d") { Description = "The folder for the image and chart history.", ValueName = "directory", Group = "Files" };
    private readonly Option<string> _log = new("--log") { Description = "Add what happened to this file.", ValueName = "file", Group = "Files" };
    private readonly Option<string> _exportJson = new("--export-json") { Description = "Save the loaded layout as JSON.", ValueName = "file", Group = "Files" };
    private readonly Option<bool> _exportOnly = new("--export-only") { Description = "Stop after --export-json.", Group = "Files" };

    public static Command Create() => new RenderCommand().CreateCommand();

    private Command CreateCommand() {
        var command = new Command("render", "Draws a layout and sets it as the wallpaper.") {
            _layout, _config, _script, _powerShell, _module, _scriptTimeout, _monitor, _allMonitors, _target, _noApply, _noSlideshow,
            _output, _directory, _log, _exportJson, _exportOnly
        };
        command.Examples.Add(new CommandExample("powerbginfo layout.json --all-monitors", "Set the wallpaper on every monitor"));
        command.Examples.Add(new CommandExample("powerbginfo layout.json --no-apply --output preview.png", "Only write the image"));
        command.Validate(check => {
            var line = check.ParseResult;
            var layouts = new[] { line.IsGiven(_layout), line.IsGiven(_config), line.IsGiven(_script) }.Count(given => given);
            if (layouts != 1) check.AddError("Give one layout: a JSON file or --script <file>.");
            if (line.IsGiven(_monitor) && line.GetValue(_allMonitors)) check.AddError("Use either --monitor or --all-monitors.");
            if (line.GetValue(_exportOnly) && !line.IsGiven(_exportJson)) check.AddError("--export-only needs --export-json <file>.");
        });
        command.SetAction(Run);
        return command;
    }

    private int Run(CommandContext context) {
        OwnConsoleWindow.Hide();
        var log = PathOf(context, _log) is { } logPath ? new RunLog(logPath) : null;
        var started = DateTime.UtcNow;
        log?.Write("Started for " + (PathOf(context, _script) ?? Layout(context)));
        try {
            foreach (var path in Render(context, message => {
                Console.Error.WriteLine("Warning: " + message);
                log?.Write("Warning: " + message);
            })) {
                Console.WriteLine(path);
                log?.Write("Wrote " + path);
            }
        } catch (Exception problem) {
            // The screen gets the reason; the log also gets the details support needs.
            log?.Write("Error: " + problem);
            return CommandLine.Fail(problem);
        }
        log?.Write($"Finished in {(DateTime.UtcNow - started).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s");
        return ExitCode.Success;
    }

    private string? Layout(CommandContext context) => PathOf(context, _config) ?? Expand(context.GetValue(_layout));

    private static string? PathOf(CommandContext context, Option<string> option) => Expand(context.GetValue(option));

    /// <summary>Fills in names such as %LOCALAPPDATA%: a scheduled task has no shell that does it.</summary>
    private static string? Expand(string? path) => string.IsNullOrWhiteSpace(path) ? null : Environment.ExpandEnvironmentVariables(path);

    private IReadOnlyList<string> Render(CommandContext context, Action<string> warning) {
        var script = PathOf(context, _script);
        var configuration = script != null
            ? PowerShellConfigurationLoader.Load(script, PathOf(context, _module), PathOf(context, _powerShell), context.GetValue(_scriptTimeout))
            : BgInfoConfigurationJson.Load(Layout(context)!, null, warning);

        if (PathOf(context, _output) is { } output) configuration.OutputFileName = output;
        if (PathOf(context, _directory) is { } directory) configuration.ConfigurationDirectory = directory;
        if (context.ParseResult.IsGiven(_monitor)) configuration.MonitorIndex = context.GetValue(_monitor);
        if (context.ParseResult.IsGiven(_target)) configuration.Target = context.GetValue(_target);
        if (context.GetValue(_noApply)) configuration.Target = BgInfoTarget.File;
        if (context.GetValue(_noSlideshow)) configuration.PreserveWallpaperSlideshow = false;

        if (PathOf(context, _exportJson) is { } export) {
            var exportPath = Path.GetFullPath(export);
            Directory.CreateDirectory(Path.GetDirectoryName(exportPath)!);
            BgInfoConfigurationJson.Save(configuration, exportPath);
            if (context.GetValue(_exportOnly)) return new[] { exportPath };
        }

        // A script's folder is the base of a relative --directory too, so a scheduled task does not write to System32.
        if (script != null && !Path.IsPathRooted(configuration.ConfigurationDirectory) && configuration.ConfigurationDirectory.Length > 0) {
            configuration.ConfigurationDirectory = Path.GetFullPath(configuration.ConfigurationDirectory, Path.GetDirectoryName(Path.GetFullPath(script))!);
        }

        return context.GetValue(_allMonitors)
            ? BgInfoRunner.RunForAllMonitors(configuration, warning)
            : new[] { BgInfoRunner.Run(configuration, warning) };
    }

    private static TimeSpan ParseTimeout(string text) {
        var unit = text.Length > 0 ? char.ToLowerInvariant(text[^1]) : ' ';
        var number = char.IsLetter(unit) ? text[..^1] : text;
        var seconds = unit switch { 'm' => 60, 'h' => 3600, _ => 1 };
        if (char.IsLetter(unit) && unit is not ('s' or 'm' or 'h') ||
            !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 1 || (long)value * seconds > 86400) {
            throw new FormatException("The script timeout must be from 1 second to 24 hours, for example 90 or 2m.");
        }
        return TimeSpan.FromSeconds(value * seconds);
    }
}
