using ChartForgeX.Primitives;
using DesktopManager;

namespace PowerBGInfo.Tests;

public sealed class BgInfoAllMonitorsTests : IDisposable {
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("PowerBGInfo-AllMonitors-");
    private readonly FakeWallpaperService _wallpaper = new();

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void EachImageHasTheSizeOfItsMonitorAndTheRunCountsAsOneChartSample() {
        var config = Configuration(BgInfoTarget.File);
        config.Background = new BgInfoBackground();
        config.OutputFileName = "wall.png";
        config.MonitorIndex = 7;
        config.Charts.Add(new BgInfoChart { Id = "load", Title = "Load", Values = new[] { 40d }, UseHistory = true, AppendValues = true });

        var outputs = Generator().GenerateForAllMonitors(config);

        Assert.Equal(new[] { "wall-monitor-2.png", "wall-monitor-0.png" }, outputs.Select(Path.GetFileName));
        Assert.Equal(new[] { (200, 300), (320, 180) }, outputs.Select(Size));
        Assert.Single(ChartHistoryStore.Load(Path.Combine(_folder.FullName, "Charts", "load.txt")));
        Assert.Equal(("wall.png", 7), (config.OutputFileName, config.MonitorIndex));
    }

    [Fact]
    public void LockScreenAndOtherProfilesGetOnlyThePrimaryMonitorsImage() {
        var config = Configuration(BgInfoTarget.Both);
        config.Background = new BgInfoBackground { Width = 32, Height = 18 };
        config.ApplyToAllUsers = true;

        Assert.Equal(2, Generator().GenerateForAllMonitors(config).Count);

        Assert.Equal((2, 1, 1), (_wallpaper.Calls, _wallpaper.LogonCalls, _wallpaper.AllUsersCalls));
        Assert.Equal((BgInfoTarget.Both, true), (config.Target, config.ApplyToAllUsers));
    }

    [Fact]
    public void ARunningSlideshowIsRenderedOnceAndStillReachesTheLockScreen() {
        var picture = Path.Combine(_folder.FullName, "picture.png");
        using (var image = new BgInfoRasterImage()) {
            image.Create(picture, 32, 18, ChartColors.DarkBlue);
            image.Save(picture);
        }
        _wallpaper.Slideshow = new DesktopWallpaperSlideshow { State = DesktopSlideshowState.Enabled | DesktopSlideshowState.Slideshow, ImagePaths = new[] { picture } };

        Assert.Single(Generator().GenerateForAllMonitors(Configuration(BgInfoTarget.Both)));

        Assert.Equal((1, 0, 1), (_wallpaper.SlideshowCalls, _wallpaper.Calls, _wallpaper.LogonCalls));
    }

    private BgInfoConfiguration Configuration(BgInfoTarget target) => new() {
        ConfigurationDirectory = _folder.FullName, Target = target, ForceWallpaperRefresh = false
    };

    private BgInfoGenerator Generator() => new(new ImageService(), _wallpaper) {
        Monitors = () => new[] {
            new BgInfoMonitor { Index = 0, Width = 320, Height = 180 },
            new BgInfoMonitor { Index = 2, Width = 200, Height = 300, Primary = true }
        }
    };

    private static (int, int) Size(string path) {
        using var image = BgInfoRasterImage.Load(path);
        return (image.Width, image.Height);
    }
}
