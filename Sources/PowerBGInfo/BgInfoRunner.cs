using System;

namespace PowerBGInfo;

/// <summary>
/// Executes BGInfo generation using default services.
/// </summary>
public static class BgInfoRunner {
    /// <summary>
    /// Generates the BGInfo image based on the provided configuration.
    /// </summary>
    /// <param name="configuration">BGInfo configuration.</param>
    /// <returns>Path to the generated image.</returns>
    public static string Run(BgInfoConfiguration configuration) => Run(configuration, null);

    /// <summary>
    /// Generates the BGInfo image and reports warnings, for example a base image that is PowerBGInfo's own earlier output.
    /// </summary>
    /// <param name="configuration">BGInfo configuration.</param>
    /// <param name="warning">Receives each warning; null ignores them.</param>
    /// <returns>Path to the generated image.</returns>
    public static string Run(BgInfoConfiguration configuration, Action<string>? warning) {
        if (configuration == null) throw new ArgumentNullException(nameof(configuration));
        return CreateGenerator(warning).Generate(configuration);
    }

    /// <summary>
    /// Generates one image per monitor, each at the size of its own screen, and applies them to the configured target.
    /// </summary>
    /// <param name="configuration">BGInfo configuration. Its monitor index is ignored.</param>
    /// <param name="warning">Receives each warning; null ignores them.</param>
    /// <returns>Paths to the generated images, in monitor order.</returns>
    public static IReadOnlyList<string> RunForAllMonitors(BgInfoConfiguration configuration, Action<string>? warning) {
        if (configuration == null) throw new ArgumentNullException(nameof(configuration));
        return CreateGenerator(warning).GenerateForAllMonitors(configuration);
    }

    private static BgInfoGenerator CreateGenerator(Action<string>? warning) =>
        new(new ImageService(), new WallpaperService { Warning = warning }) { Warning = warning };
}
