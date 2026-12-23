namespace PowerBGInfo;

public partial class BgInfoGenerator {
    private IReadOnlyList<BgInfoMonitor> _fileMonitors = Array.Empty<BgInfoMonitor>();
    private (IReadOnlyList<BgInfoChart> Charts, IReadOnlyList<IReadOnlyList<double>> Values)? _sampledCharts;
    private (IReadOnlyList<BgInfoVariable> Source, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string>>> Values)? _variables;
    private bool _updatedSlideshow;

    /// <summary>Replaces the monitor lookup of <see cref="GenerateForAllMonitors"/>; tests use it to stand in for a desktop.</summary>
    internal Func<IReadOnlyList<BgInfoMonitor>> Monitors { get; set; } = BgInfoMonitorProvider.GetMonitors;

    /// <summary>
    /// Generates the BGInfo image and returns its path. Runs for the same
    /// user serialize across processes and sessions through rendering and application.
    /// </summary>
    /// <param name="config">Configuration controlling layout and output.</param>
    /// <returns>Path to the generated image.</returns>
    /// <exception cref="TimeoutException">Another run for this user has not finished within five minutes.</exception>
    public string Generate(BgInfoConfiguration config) {
        if (config == null) throw new ArgumentNullException(nameof(config));
        return RunOnce(() => GenerateAndResetTheme(config));
    }

    /// <summary>
    /// Generates one image per monitor, each named after its monitor. Generated backgrounds get the size of the screen;
    /// a fixed image keeps its own. System values and chart samples are read once
    /// and shared by all images. The lock screen and other users' profiles hold one image, so they get the primary monitor's.
    /// Without a readable monitor, or while a Windows slideshow covers the desktop, this is the same as <see cref="Generate"/>.
    /// </summary>
    /// <param name="config">Configuration controlling layout and output. Its monitor index is ignored.</param>
    /// <returns>Paths to the generated images, the primary monitor's first.</returns>
    /// <exception cref="TimeoutException">Another run for this user has not finished within five minutes.</exception>
    public IReadOnlyList<string> GenerateForAllMonitors(BgInfoConfiguration config) {
        if (config == null) throw new ArgumentNullException(nameof(config));
        return RunOnce(() => GenerateMonitors(config));
    }

    // Runs under the generation lock, so an overlapping run of the same objects never sees the temporary settings.
    private IReadOnlyList<string> GenerateMonitors(BgInfoConfiguration config) {
        var monitors = Monitors();
        if (monitors.Count == 0) {
            WriteWarning("No monitor size could be read, so one image is generated.");
            return new[] { GenerateAndResetTheme(config) };
        }

        var (monitorIndex, outputFileName, target, applyToAllUsers) = (config.MonitorIndex, config.OutputFileName, config.Target, config.ApplyToAllUsers);
        var shared = monitors.FirstOrDefault(monitor => monitor.Primary) ?? monitors[0];
        var outputs = new List<string>();
        _fileMonitors = monitors;
        try {
            // The primary monitor's run does the shared work, so it must not be the one a slideshow or a failure skips.
            foreach (var monitor in monitors.OrderByDescending(monitor => monitor == shared)) {
                config.MonitorIndex = monitor.Index;
                config.OutputFileName = MonitorFileName(outputFileName, monitor.Index);
                config.ApplyToAllUsers = applyToAllUsers && monitor == shared;
                config.Target = monitor == shared ? target : target & ~BgInfoTarget.LogonScreen;
                // A run that only sets the lock screen has nothing left to do for the other monitors.
                if (config.Target == 0) continue;
                try {
                    outputs.Add(GenerateAndResetTheme(config));
                } catch {
                    WriteWarning($"Monitor {monitor.Index} failed. Finished before it: {(outputs.Count == 0 ? "none" : string.Join(", ", outputs))}.");
                    throw;
                }
                if (_updatedSlideshow) break;
            }
            return outputs;
        } finally {
            _fileMonitors = Array.Empty<BgInfoMonitor>();
            (config.MonitorIndex, config.OutputFileName, config.Target, config.ApplyToAllUsers) = (monitorIndex, outputFileName, target, applyToAllUsers);
        }
    }

    private static string MonitorFileName(string outputFileName, int monitorIndex) {
        if (string.IsNullOrWhiteSpace(outputFileName)) return $"PowerBgInfo-monitor-{monitorIndex}.png";
        var extension = Path.GetExtension(outputFileName);
        return outputFileName.Substring(0, outputFileName.Length - extension.Length) + $"-monitor-{monitorIndex}" + extension;
    }

    /// <summary>Expands the entries with volume values that are read once per run, so all its images agree.</summary>
    private IReadOnlyList<BgInfoEntry> ExpandEntries(BgInfoConfiguration config) {
        if (_variables is not { } read || !ReferenceEquals(read.Source, config.Variables)) {
            _variables = read = (config.Variables, BgInfoVariableResolver.ResolveVariables(config.Variables));
        }
        return BgInfoVariableResolver.ExpandEntries(config, read.Values, _text);
    }

    private T RunOnce<T>(Func<T> generate) {
        using var generation = BgInfoGenerationLease.Acquire();
        _text = new BgInfoTextResolver(Warning);
        _sampledCharts = null;
        _variables = null;
        var timeLimit = new SystemInfoTimeLimit(SystemInfoTimeLimit.PerRun);
        T output;
        try {
            output = generate();
        } finally {
            timeLimit.Dispose();
        }
        if (timeLimit.WasReached) {
            WriteWarning($"Reading system values took longer than {SystemInfoTimeLimit.PerRun.TotalSeconds:0} seconds, so some are missing from this wallpaper.");
        }
        return output;
    }

    private string GenerateAndResetTheme(BgInfoConfiguration config) {
        _updatedSlideshow = false;
        try {
            return GenerateCore(config);
        } finally {
            config.LiveTheme?.Reset(config);
        }
    }
}
