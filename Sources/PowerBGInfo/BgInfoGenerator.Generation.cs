namespace PowerBGInfo;

public partial class BgInfoGenerator {
    /// <summary>
    /// Generates the BGInfo image and returns its path. Runs for the same
    /// user serialize across processes and sessions through rendering and application.
    /// </summary>
    /// <param name="config">Configuration controlling layout and output.</param>
    /// <returns>Path to the generated image.</returns>
    /// <exception cref="TimeoutException">Another run for this user has not finished within five minutes.</exception>
    public string Generate(BgInfoConfiguration config) {
        if (config == null) throw new ArgumentNullException(nameof(config));
        using var generation = BgInfoGenerationLease.Acquire();
        var timeLimit = new SystemInfoTimeLimit(SystemInfoTimeLimit.PerRun);
        string output;
        try {
            output = GenerateCore(config);
        } finally {
            timeLimit.Dispose();
            config.LiveTheme?.Reset(config);
        }
        if (timeLimit.WasReached) {
            WriteWarning($"Reading system values took longer than {SystemInfoTimeLimit.PerRun.TotalSeconds:0} seconds, so some are missing from this wallpaper.");
        }
        return output;
    }
}
