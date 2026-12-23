using System.Text.Json;

namespace PowerBGInfo.Tests;

public sealed class BgInfoConfigurationValidatorTests : IDisposable {
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("PowerBGInfo-Validator-");

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void ReportsWhatWouldBeWrongOnAnotherComputerWithItsPlace() {
        var host = SystemInfoProvider.GetValue("HostName");
        var problems = Validate(new {
            FilePath = "missing.jpg",
            Entries = new object[] {
                new { Name = "A", Value = $"This is {host}." },
                new { Name = "B", Value = "{{HostName}}" },
                new { Name = "C", Value = $"x{host}x" },
                // No computer has this volume, and the text must be checked all the same.
                new { Name = "{{DriveLetter}}", Value = "{{FreePercnt}}", ForEach = "Drives" }
            },
            Variables = new[] { new { Name = "Drives", Provider = "Volumes", Argument = "/no-such-volume" } },
            VisualCanvases = new[] { new { HeroBadgeImagePath = "badge.png" } },
            Widgets = new[] { new { Kind = "Metric", Label = "Up", Value = "{{Uptme}}" } }
        });

        Assert.Collection(problems.OrderBy(problem => problem, StringComparer.Ordinal),
            problem => Assert.Matches(@"^Entries\[0\]\.Value: .*\{\{(HostName|FQDN)\}\}", problem),
            problem => Assert.Matches(@"^Entries\[3\]\.Value: .*Did you mean 'FreePercent'", problem),
            problem => Assert.Matches(@"^FilePath: .*missing\.jpg' was not found", problem),
            problem => Assert.Matches(@"^VisualCanvases\[0\]\.HeroBadgeImagePath: .*badge\.png' was not found", problem),
            problem => Assert.Matches(@"^Widgets\[0\]\.Value: .*Did you mean 'Uptime'", problem));
    }

    [Fact]
    public void TheHelpDeskExampleIsReadyToDeploy() {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "PowerBGInfo.psd1"))) root = root.Parent;

        Assert.Empty(BgInfoConfigurationValidator.Validate(Path.Combine(root!.FullName, "Examples", "Configuration", "PowerBGInfo.HelpDesk.json")));
    }

    private IReadOnlyList<string> Validate(object layout) {
        var path = Path.Combine(_folder.FullName, "layout.json");
        File.WriteAllText(path, JsonSerializer.Serialize(layout));
        return BgInfoConfigurationValidator.Validate(path);
    }
}
