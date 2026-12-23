using System.Globalization;
using ChartForgeX.Primitives;

namespace PowerBGInfo;

public static partial class BgInfoConfigurationJson {
    private static readonly HashSet<string> ColorKeys = new(StringComparer.OrdinalIgnoreCase) {
        "Accent", "SecondaryAccent", "ThemeAccent", "BackgroundTop", "BackgroundBottom", "TileGlassTop", "TileGlassBottom",
        "HeroBadgeTop", "HeroBadgeBottom", "GradientStart", "GradientEnd", "Palette", "StatusOk", "StatusWarning", "StatusCritical", "StatusInfo", "Ok", "Info"
    };

    /// <summary>Reports keys that no setting reads and colors that cannot be parsed, each with its place in the file.</summary>
    private static void CheckKeys(IDictionary<string, object?> node, Type type, string path, Action<string> warning) {
        var properties = SettingsOf(type)!;
        foreach (var pair in node) {
            if (IsNote(pair.Key)) continue;
            var place = path.Length == 0 ? pair.Key : path + "." + pair.Key;
            if (!properties.TryGetValue(pair.Key, out var valueType)) {
                warning($"{place} is not a known setting and is ignored.{BgInfoNameSuggestion.For(pair.Key, properties.Keys)}");
                continue;
            }

            if (pair.Value is IDictionary<string, object?> child) {
                if (IsSettingsObject(valueType)) CheckKeys(child, valueType, place, warning);
                continue;
            }
            var isColor = ColorKeys.Contains(pair.Key) || pair.Key.EndsWith("Color", StringComparison.OrdinalIgnoreCase);
            if (pair.Value is IList<object?> items) {
                var itemType = valueType.IsGenericType ? valueType.GetGenericArguments()[0] : valueType;
                for (var i = 0; i < items.Count; i++) {
                    if (items[i] is IDictionary<string, object?> item && IsSettingsObject(itemType)) CheckKeys(item, itemType, $"{place}[{i}]", warning);
                    else if (isColor) CheckColor(items[i], $"{place}[{i}]", warning);
                }
            } else if (isColor) {
                CheckColor(pair.Value, place, warning);
            }
        }
    }

    /// <summary>Whether editors and people keep notes under this key, so it is not a setting.</summary>
    internal static bool IsNote(string key) =>
        key.StartsWith("$", StringComparison.Ordinal) || key.StartsWith("_", StringComparison.Ordinal) || key.StartsWith("//", StringComparison.Ordinal);

    private static bool IsSettingsObject(Type type) => SettingsOf(type) != null;

    /// <summary>Setting names and types of a file block, or null for lists, maps and plain values.</summary>
    private static Dictionary<string, Type>? SettingsOf(Type type) {
#if NET472
        return type.DeclaringType != typeof(BgInfoConfigurationJson) ? null
            : type.GetProperties().ToDictionary(property => property.Name, property => property.PropertyType, StringComparer.OrdinalIgnoreCase);
#else
        // Generated metadata survives trimming in the native CLI, where reflection would find no properties.
        var info = BgInfoConfigurationJsonSerializerContext.Default.GetTypeInfo(type);
        return info?.Kind != System.Text.Json.Serialization.Metadata.JsonTypeInfoKind.Object ? null
            : info.Properties.ToDictionary(property => property.Name, property => property.PropertyType, StringComparer.OrdinalIgnoreCase);
#endif
    }

    private static void CheckColor(object? value, string place, Action<string> warning) {
        var text = BgInfoJsonTree.ScalarText(value);
        if (!string.IsNullOrWhiteSpace(text) && !BgInfoColorParser.TryParse(text!, out _)) warning($"{place}: '{text}' is not a color and is ignored.");
    }

    /// <summary>Reads the theme keys. A mistake there is reported and leaves the file unthemed or at its default.</summary>
    private static BgInfoTheme? ReadTheme(BgInfoConfigurationFile model, Action<string> warning, out double? scale, out ChartColor? accent) {
        scale = 1d;
        accent = null;
        if (string.IsNullOrWhiteSpace(model.Theme)) {
            foreach (var (key, value) in new[] { (nameof(model.ThemeMode), model.ThemeMode), (nameof(model.ThemeAccent), model.ThemeAccent), (nameof(model.Scale), model.Scale) }) {
                if (value != null) warning($"{key} only applies together with Theme and is ignored.");
            }
            return null;
        }
        if (!TryParseDefinedEnumName(model.Theme, out BgInfoThemePreset preset)) {
            warning($"Theme: '{model.Theme}' is not a theme and is ignored. Use {string.Join(", ", Enum.GetNames(typeof(BgInfoThemePreset)))}.");
            return null;
        }
        var mode = BgInfoThemeMode.Dark;
        if (!string.IsNullOrWhiteSpace(model.ThemeMode) && !TryParseDefinedEnumName(model.ThemeMode, out mode)) {
            warning($"ThemeMode: '{model.ThemeMode}' is not Light or Dark. Dark is used.");
            mode = BgInfoThemeMode.Dark;
        }
        if (!string.IsNullOrWhiteSpace(model.ThemeAccent) && BgInfoColorParser.TryParse(model.ThemeAccent!, out var parsedAccent)) accent = parsedAccent;
        scale = ReadScale(model.Scale, warning);
        return BgInfoTheme.Create(preset, mode, accent, scale ?? 1d);
    }

    /// <summary>Reads a scale number, or null for Auto.</summary>
    private static double? ReadScale(object? value, Action<string> warning) {
        var text = BgInfoJsonTree.ScalarText(value)?.Trim();
        if (string.IsNullOrEmpty(text)) return 1d;
        if (string.Equals(text, "Auto", StringComparison.OrdinalIgnoreCase)) return null;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var scale) && scale >= 0.5d && scale <= 4d) return scale;
        warning($"Scale: '{text}' is not Auto or a number from 0.5 to 4. Auto is used.");
        return null;
    }

    /// <summary>Gives nested blocks the file's mode before mapping, so their own defaults follow it.</summary>
    private static void InheritThemeMode(BgInfoConfigurationFile model, BgInfoThemeMode mode) {
        foreach (var chart in model.Charts ?? new()) if (chart != null) chart.ThemeMode ??= mode.ToString();
        foreach (var topology in model.Topologies ?? new()) if (topology != null) topology.Theme ??= mode.ToString();
        foreach (var visual in model.VisualCanvases ?? new()) if (visual != null) visual.ThemeMode ??= mode.ToString();
        foreach (var widget in model.Widgets ?? new()) if (widget != null) widget.ThemeMode ??= mode.ToString();
    }

    /// <summary>Colors entry roles in a file without a theme: status colors exist there, theme colors do not.</summary>
    private static void ApplyRolesWithoutTheme(BgInfoConfiguration configuration, Action<string> warning) {
        for (var i = 0; i < configuration.Entries.Count; i++) {
            var entry = configuration.Entries[i];
            if (entry.Role == BgInfoTextRole.None) continue;
            var color = BgInfoThemeApplier.RoleColor(entry.Role, null);
            if (!color.HasValue) warning($"Entries[{i}].Role: {entry.Role} uses the Theme colors; the file has no theme.");
            else if (entry.Type == BgInfoEntryType.Label) entry.Color ??= color;
            else entry.ValueColor ??= color;
        }
    }

    internal static IDictionary<string, object?> ToTree(BgInfoConfiguration configuration) =>
        BgInfoJsonTree.Parse(Serialize(MapFromConfiguration(configuration)));
}
