using System.Text.RegularExpressions;

namespace PowerBGInfo;

/// <summary>Checks a JSON layout before it is deployed, without rendering it.</summary>
public static class BgInfoConfigurationValidator {
    // These name files and values, so finding a computer or user name in them is not a mistake.
    private static readonly HashSet<string> NonTextKeys = new(StringComparer.OrdinalIgnoreCase) {
        "BuiltinValue", "ForEach", "Id", "FilePath", "ConfigurationDirectory", "OutputFileName", "ImagePath", "Path", "HeroBadgeImagePath"
    };

    /// <summary>
    /// Loads a layout and returns everything that would be missing, ignored or wrong on another computer.
    /// </summary>
    /// <param name="path">Path to the JSON configuration file.</param>
    /// <returns>One message per problem, with its place in the file. Empty when nothing was found.</returns>
    /// <remarks>A layout that cannot be rendered at all throws the same exception as rendering it.</remarks>
    public static IReadOnlyList<string> Validate(string path) {
        var problems = new List<string>();
        var configuration = BgInfoConfigurationJson.Load(path, null, problems.Add);

        // Placeholder text stands in for the values, so no system query runs.
        var text = new BgInfoTextResolver(problems.Add, name => name);
        BgInfoVariableResolver.ExpandEntries(configuration, BgInfoVariableResolver.SampleVariables(configuration.Variables), text);
        text.Fill(configuration).Dispose();

        CheckFile(configuration.FilePath, "FilePath", problems);
        CheckFile(configuration.Background?.ImagePath, "Background.ImagePath", problems);
        for (var i = 0; i < configuration.Images.Count; i++) CheckFile(configuration.Images[i]?.Path, $"Images[{i}].Path", problems);
        for (var i = 0; i < configuration.VisualCanvases.Count; i++) {
            if (configuration.VisualCanvases[i] is { HeroBadgeVisible: true } canvas) CheckFile(canvas.HeroBadgeImagePath, $"VisualCanvases[{i}].HeroBadgeImagePath", problems);
        }

        CheckFixedValues(BgInfoJsonTree.Parse(File.ReadAllText(path)), string.Empty, ReadOwnValues(), problems);
        return problems;
    }

    private static void CheckFile(string? path, string place, List<string> problems) {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!File.Exists(path)) {
            problems.Add($"{place}: '{path}' was not found.");
            return;
        }
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 0 && Path.GetFullPath(path!).StartsWith(profile + Path.DirectorySeparatorChar, BgInfoPaths.Comparison)) {
            problems.Add($"{place}: '{path}' is in your user profile, which other users and computers cannot read.");
        }
    }

    /// <summary>Reads the values that identify this computer and user, most specific first.</summary>
    private static List<(string Name, Regex Pattern)> ReadOwnValues() {
        var own = new List<(string, Regex)>();
        foreach (var name in new[] { "FQDN", "HostName", "IPv4Address", "MacAddress", "UserName" }) {
            var value = SystemInfoProvider.GetValue(name);
            if (string.IsNullOrWhiteSpace(value) || value == SystemInfoProvider.Unknown) continue;
            // User names such as "admin" are ordinary words, so only a text that is nothing else counts.
            // A computer with several addresses lists them all in one value.
            foreach (var part in value.Split(new[] { " / " }, StringSplitOptions.RemoveEmptyEntries)) {
                var pattern = name == "UserName" ? "^" + Regex.Escape(part) + "$" : @"(?<![\w-])" + Regex.Escape(part) + @"(?![\w-]|\.\w)";
                own.Add((name, new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)));
            }
        }
        return own;
    }

    private static void CheckFixedValues(object? node, string place, List<(string Name, Regex Pattern)> own, List<string> problems) {
        switch (node) {
            case IDictionary<string, object?> block:
                foreach (var pair in block) {
                    if (NonTextKeys.Contains(pair.Key) || BgInfoConfigurationJson.IsNote(pair.Key)) continue;
                    CheckFixedValues(pair.Value, place.Length == 0 ? pair.Key : place + "." + pair.Key, own, problems);
                }
                break;
            case IList<object?> items:
                for (var i = 0; i < items.Count; i++) CheckFixedValues(items[i], $"{place}[{i}]", own, problems);
                break;
            default:
                var text = BgInfoJsonTree.ScalarText(node);
                if (string.IsNullOrWhiteSpace(text)) break;
                foreach (var (name, pattern) in own) {
                    if (!pattern.IsMatch(text!)) continue;
                    problems.Add($"{place}: '{text}' holds this computer's {name} as fixed text. Use {{{{{name}}}}} to show each computer's own.");
                    break;
                }
                break;
        }
    }
}
