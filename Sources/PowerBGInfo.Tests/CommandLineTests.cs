using ChartForgeX.Primitives;
using PowerBGInfo.Cli;

namespace PowerBGInfo.Tests;

public sealed class CommandLineTests : IDisposable {
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("PowerBGInfo-CommandLine-");

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void CliDirectoryOverrideRebasesTheRelativeJsonOutputBeforeRendering() {
        var originalDirectory = Path.Combine(_folder.FullName, "original-output");
        var overriddenDirectory = Path.Combine(_folder.FullName, "overridden-output");
        var configurationPath = Path.Combine(_folder.FullName, "configuration.json");
        BgInfoConfigurationJson.Save(new BgInfoConfiguration {
            ConfigurationDirectory = originalDirectory,
            OutputFileName = "nested\\render.png",
            Target = BgInfoTarget.File,
            Background = new BgInfoBackground { Width = 16, Height = 12, Color = ChartColors.DarkBlue }
        }, configurationPath);

        var exitCode = Program.Main(new[] {
            "--config", configurationPath, "--directory", overriddenDirectory, "--no-apply"
        });

        Assert.Equal(0, exitCode);
        var expected = Path.Combine(overriddenDirectory, "nested", "render.png");
        using var image = BgInfoRasterImage.Load(expected);
        Assert.Equal(16, image.Width);
        Assert.Equal(12, image.Height);
        Assert.False(Directory.Exists(originalDirectory));
    }

    [Theory]
    [InlineData(0, "layout.json", "--no-apply")]
    [InlineData(0, "RENDER", "layout.json", "--Target", "File")]
    [InlineData(1, "missing.json", "--no-apply")]
    [InlineData(2, "layout.json", "--config", "layout.json", "--no-apply")]
    [InlineData(2, "layout.json", "--no-aply")]
    [InlineData(2, "layout.json", "--no-apply", "--monitor", "0", "--all-monitors")]
    [InlineData(2, "--script", "layout.ps1", "--script-timeout", "0")]
    [InlineData(0, "validate", "layout.json")]
    [InlineData(1, "validate", "layout.json", "--strict")]
    public void ExitCodeTellsAFailedRunFromAMistypedLine(int expected, params string[] line) {
        File.WriteAllText(Path.Combine(_folder.FullName, "layout.json"),
            """{ "OutputFileName": "out.png", "Background": { "Width": 16, "Height": 12 }, "Entries": [ { "Name": "Computer", "BuiltinValue": "HostNam" } ] }""");
        var arguments = line.Select(word => word.EndsWith(".json", StringComparison.Ordinal) ? Path.Combine(_folder.FullName, word) : word).ToArray();

        Assert.Equal(expected, Program.Main(arguments));
    }

    [Fact]
    public void LogHoldsTheWarningsTheImageAndTheReasonOfAFailure() {
        var layout = Path.Combine(_folder.FullName, "layout.json");
        var log = Path.Combine(_folder.FullName, "logs", "run.log");
        File.WriteAllText(layout, """{ "OutputFileName": "out.png", "Backgruond": {}, "Background": { "Width": 16, "Height": 12 } }""");

        Assert.Equal(0, Program.Main([layout, "--no-apply", "--log", log]));
        File.Delete(layout);
        Assert.Equal(1, Program.Main([layout, "--no-apply", "--log", log]));

        var text = File.ReadAllText(log);
        Assert.Contains("Warning: Backgruond is not a known setting", text);
        Assert.Contains("Wrote " + Path.Combine(_folder.FullName, "out.png"), text);
        Assert.Contains("Error: System.IO.FileNotFoundException", text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnwritableLogDoesNotStopTheRun(bool root) {
        var layout = Path.Combine(_folder.FullName, "layout.json");
        File.WriteAllText(layout, """{ "OutputFileName": "out.png", "Background": { "Width": 16, "Height": 12 } }""");

        // A folder cannot be opened as a file.
        var log = root ? Path.GetPathRoot(_folder.FullName)! : _folder.FullName;
        Assert.Equal(0, Program.Main([layout, "--no-apply", "--log", log]));
        Assert.True(File.Exists(Path.Combine(_folder.FullName, "out.png")));
    }

    [Fact]
    public void ARelativeDirectoryStartsAtTheScriptAndNotAtTheCallersFolder() {
        var script = Path.Combine(_folder.FullName, "layout.ps1");
        File.WriteAllText(script, "'layout.json'");
        File.WriteAllText(Path.Combine(_folder.FullName, "layout.json"), """{ "OutputFileName": "out.png", "Background": { "Width": 16, "Height": 12 } }""");

        Assert.Equal(0, Program.Main(["--script", script, "--directory", "Rendered", "--no-apply"]));

        Assert.True(File.Exists(Path.Combine(_folder.FullName, "Rendered", "out.png")));
    }
}
