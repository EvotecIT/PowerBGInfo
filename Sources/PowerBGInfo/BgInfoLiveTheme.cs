using System.Runtime.CompilerServices;

namespace PowerBGInfo;

/// <summary>
/// The theme and scale a JSON file names. It remembers which keys the file sets, so the theme can be applied
/// again for the size of each output, and saving writes back only what the author chose.
/// </summary>
internal sealed class BgInfoLiveTheme {
    private const double DefaultScreenSide = 1080d;
    private readonly Dictionary<object, AuthoredKeys> _authored = new(ReferenceComparer.Instance);
    private readonly AuthoredKeys _root;
    private readonly bool _hasLayout;
    private BgInfoTheme _theme;

    /// <summary>Applies the theme to a configuration and attaches itself to it.</summary>
    public BgInfoLiveTheme(BgInfoTheme theme, double? scale, ChartForgeX.Primitives.ChartColor? accent, BgInfoConfiguration config, IDictionary<string, object?> authored) {
        // Snapshots taken below must already be written the way a themed file is.
        config.LiveTheme = this;
        Scale = scale;
        Accent = accent;
        _theme = theme;
        _root = new AuthoredKeys(authored);
        _hasLayout = config.Layout != null;
        if (config.Layout == null) {
            config.Layout = new BgInfoLayout();
            _authored[config.Layout] = new AuthoredKeys(new Dictionary<string, object?>());
        }
        foreach (var (item, node) in Pair(config, authored)) _authored[item] = new AuthoredKeys(node, item);
        Apply(config, scale ?? 1d);
    }

    public BgInfoThemePreset Preset => _theme.Preset;
    public BgInfoThemeMode Mode => _theme.Mode;
    public ChartForgeX.Primitives.ChartColor? Accent { get; }
    /// <summary>Fixed scale, or null to follow the output size.</summary>
    public double? Scale { get; }
    public bool IsAutoScale => !Scale.HasValue;

    /// <summary>Scale for an output size. The short side counts, so ultrawide and portrait screens keep readable text.</summary>
    internal static double ScaleFor(int width, int height) =>
        Math.Max(0.5d, Math.Min(4d, Math.Round(Math.Min(width, height) / DefaultScreenSide, 2)));

    /// <summary>Applies the theme for an output size. Values changed in code since loading are kept.</summary>
    public void FitTo(BgInfoConfiguration config, int width, int height) {
        var scale = ScaleFor(width, height);
        foreach (var visual in config.VisualCanvases) {
            if (visual == null) continue;
            visual.ScreenScale = OwnScale(visual) is { } own && !IsAutoScale ? own : CanvasScale(visual, scale);
        }
        if (!IsAutoScale || scale == _theme.Scale) return;
        KeepChanges(config);
        Apply(config, scale);
    }

    // A canvas with its own size does not grow with the wallpaper, so its text and tiles stop growing at the canvas size.
    private static double CanvasScale(BgInfoVisualCanvas visual, double scale) => Math.Min(scale, OwnScale(visual) ?? scale);

    private static double? OwnScale(BgInfoVisualCanvas visual) =>
        visual.Region == BgInfoRegion.None && visual.Width > 0 && visual.Height > 0 ? Math.Max(1d, ScaleFor(visual.Width, visual.Height)) : null;

    /// <summary>Returns to the loaded sizes after a run, so the next output starts from the same place.</summary>
    public void Reset(BgInfoConfiguration config) {
        if (IsAutoScale && _theme.Scale != 1d) Apply(config, 1d);
    }

    /// <summary>Removes keys the theme filled in from a serialized configuration.</summary>
    public void RemoveThemeValues(BgInfoConfiguration config, IDictionary<string, object?> saved) {
        foreach (var (item, node) in Pair(config, saved)) {
            if (_authored.TryGetValue(item, out var keys)) keys.RemoveDefaults(node);
        }
        _root.RemoveDefaults(saved, "ConfigurationDirectory", "Theme", "ThemeMode", "ThemeAccent", "Scale",
            "Entries", "Charts", "Topologies", "VisualCanvases", "Images", "Widgets", "Variables", "Background", "Layout");
        if (!_hasLayout && saved.TryGetValue("Layout", out var layout) && layout is IDictionary<string, object?> { Count: 0 }) saved.Remove("Layout");
    }

    private void KeepChanges(BgInfoConfiguration config) {
        var current = BgInfoConfigurationJson.ToTree(config);
        _root.KeepChanges(current);
        foreach (var (item, node) in Pair(config, current)) {
            if (_authored.TryGetValue(item, out var keys)) keys.KeepChanges(node);
        }
    }

    private void Apply(BgInfoConfiguration config, double scale) {
        _theme = BgInfoTheme.Create(_theme.Preset, _theme.Mode, Accent, scale);
        BgInfoThemeApplier.Apply(config, _theme, _root.IsSet);
        if (config.Layout != null && Keys(config.Layout) is { } layout) BgInfoThemeApplier.Apply(config.Layout, _theme, layout.IsSet);
        if (config.Layout != null) config.Layout.OutputScale = scale;
        if (config.Background != null && Keys(config.Background) is { } background) BgInfoThemeApplier.Apply(config.Background, _theme, background.IsSet);
        foreach (var entry in config.Entries) if (Keys(entry) is { } keys) ApplyEntry(entry, keys);
        foreach (var chart in config.Charts) {
            if (Keys(chart) is not { } keys) continue;
            if (chart.Threshold != null) chart.Threshold.Colors ??= _theme.StatusColors;
            BgInfoThemeApplier.Apply(chart, _theme, keys.IsSet);
            keys.Place(chart.Region, scale, value => chart.Width = value, value => chart.Height = value, value => chart.OffsetX = value, value => chart.OffsetY = value);
        }
        foreach (var topology in config.Topologies) {
            if (Keys(topology) is not { } keys) continue;
            BgInfoThemeApplier.Apply(topology, _theme, keys.IsSet);
            keys.Place(topology.Region, scale, value => topology.Width = value, value => topology.Height = value, value => topology.OffsetX = value, value => topology.OffsetY = value);
        }
        foreach (var visual in config.VisualCanvases) {
            if (visual == null || Keys(visual) is not { } keys) continue;
            var canvasScale = IsAutoScale ? CanvasScale(visual, scale) : scale;
            BgInfoThemeApplier.Apply(visual, canvasScale == scale ? _theme : BgInfoTheme.Create(_theme.Preset, _theme.Mode, Accent, canvasScale), keys.IsSet);
            visual.OutputScale = canvasScale;
            if (!keys.IsSet(nameof(visual.HeroContentVisible))) visual.HeroContentVisible = AsksForHero(keys.IsSet);
        }
        foreach (var widget in config.Widgets) {
            if (widget == null || Keys(widget) is not { } keys) continue;
            if (widget is BgInfoMetricWidget { Threshold: { } metric }) metric.Colors ??= _theme.StatusColors;
            if (widget is BgInfoTreemapWidget { Threshold: { } treemap }) treemap.Colors ??= _theme.StatusColors;
            BgInfoThemeApplier.Apply(widget, _theme, keys.IsSet);
            keys.Place(widget.Region, scale, value => widget.Width = value, value => widget.Height = value, value => widget.OffsetX = value, value => widget.OffsetY = value);
        }
        foreach (var image in config.Images) {
            if (Keys(image) is not { } keys) continue;
            image.NaturalScale = scale;
            keys.Place(BgInfoRegion.None, scale, _ => { }, _ => { }, value => image.OffsetX = value, value => image.OffsetY = value);
        }

        var applied = BgInfoConfigurationJson.ToTree(config);
        _root.Baseline = applied;
        foreach (var (item, node) in Pair(config, applied)) if (Keys(item) is { } keys) keys.Baseline = node;
    }

    private void ApplyEntry(BgInfoEntry entry, AuthoredKeys keys) {
        // Labels are headings and use the primary ink; the names beside values stay muted.
        var role = entry.Role != BgInfoTextRole.None ? entry.Role
            : entry.Type == BgInfoEntryType.Label && !_root.IsSet(nameof(entry.Color)) ? BgInfoTextRole.Ink : BgInfoTextRole.None;
        var color = BgInfoThemeApplier.RoleColor(role, _theme);
        if (!color.HasValue) return;
        if (entry.Type == BgInfoEntryType.Label) {
            if (!keys.IsSet(nameof(entry.Color))) entry.Color = color;
        } else if (!keys.IsSet(nameof(entry.ValueColor))) {
            entry.ValueColor = color;
        }
    }

    private static bool AsksForHero(Func<string, bool> isSet) =>
        new[] { "Title", "Subtitle", "TitleColor", "TitleAccentColor", "SubtitleColor", "HeroBadgeTop", "HeroBadgeBottom", "HeroBadgeTextColor",
            "HeroBadgeVisible", "HeroBadgeText", "HeroBadgeImagePath", "HeroBadgeImageFit", "HeroBadgeImagePadding", "HeroBadgeImageOpacity" }.Any(isSet);

    private AuthoredKeys? Keys(object? item) => item != null && _authored.TryGetValue(item, out var keys) ? keys : null;

    /// <summary>Matches configuration objects with their JSON objects. Null list items exist on neither side.</summary>
    private static IEnumerable<(object Item, IDictionary<string, object?> Node)> Pair(BgInfoConfiguration config, IDictionary<string, object?> root) {
        if (config.Layout != null && root.TryGetValue("Layout", out var layout) && layout is IDictionary<string, object?> layoutNode) yield return (config.Layout, layoutNode);
        if (config.Background != null && root.TryGetValue("Background", out var background) && background is IDictionary<string, object?> backgroundNode) yield return (config.Background, backgroundNode);
        foreach (var (key, items) in new (string, IEnumerable<object?>)[] {
            ("Entries", config.Entries), ("Charts", config.Charts), ("Topologies", config.Topologies),
            ("VisualCanvases", config.VisualCanvases), ("Widgets", config.Widgets), ("Images", config.Images)
        }) {
            if (!root.TryGetValue(key, out var value) || value is not IList<object?> nodes) continue;
            foreach (var pair in items.Where(item => item != null).Zip(nodes.OfType<IDictionary<string, object?>>(), (item, node) => (item!, node))) yield return pair;
        }
    }

    private sealed class AuthoredKeys {
        private readonly HashSet<string> _keys;
        private readonly HashSet<string> _thresholdKeys;
        private readonly int _width, _height, _offsetX, _offsetY;

        public AuthoredKeys(IDictionary<string, object?> node, object? item = null) {
            _keys = new HashSet<string>(node.Where(pair => pair.Value != null).Select(pair => pair.Key), StringComparer.OrdinalIgnoreCase);
            _thresholdKeys = new HashSet<string>(Threshold(node)?.Keys ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            Baseline = node;
            (_width, _height, _offsetX, _offsetY) = item switch {
                BgInfoChart chart => (chart.Width, chart.Height, chart.OffsetX, chart.OffsetY),
                BgInfoTopology topology => (topology.Width, topology.Height, topology.OffsetX, topology.OffsetY),
                BgInfoWidget widget => (widget.Width, widget.Height, widget.OffsetX, widget.OffsetY),
                BgInfoImage image => (image.Width, image.Height, image.OffsetX, image.OffsetY),
                _ => (0, 0, 0, 0)
            };
        }

        /// <summary>What the object serialized to right after the theme was applied.</summary>
        public IDictionary<string, object?> Baseline { get; set; }

        public bool IsSet(string key) => _keys.Contains(key);

        /// <summary>Scales default sizes and offsets. In a region an unset size means "fill the slot".</summary>
        public void Place(BgInfoRegion region, double scale, Action<int> width, Action<int> height, Action<int> offsetX, Action<int> offsetY) {
            int Scaled(int value) => (int)Math.Round(value * scale);
            if (!IsSet("Width")) width(region == BgInfoRegion.None ? Scaled(_width) : 0);
            if (!IsSet("Height")) height(region == BgInfoRegion.None ? Scaled(_height) : 0);
            if (!IsSet("OffsetX")) offsetX(Scaled(_offsetX));
            if (!IsSet("OffsetY")) offsetY(Scaled(_offsetY));
        }

        public void KeepChanges(IDictionary<string, object?> current) {
            if (Threshold(current) is { } threshold && Threshold(Baseline) is { } applied) {
                foreach (var key in threshold.Keys) if (!IsUnchanged(key, threshold, applied)) _thresholdKeys.Add(key);
            }
            foreach (var key in current.Keys.Union(Baseline.Keys).ToArray()) if (!IsUnchanged(key, current, Baseline)) _keys.Add(key);
        }

        public void RemoveDefaults(IDictionary<string, object?> saved, params string[] keep) {
            // A threshold is written by the author, but its colors may come from the theme.
            if (_thresholdKeys.Count > 0 && Threshold(saved) is { } threshold && Threshold(Baseline) is { } applied) {
                foreach (var key in threshold.Keys.ToArray()) {
                    if (!_thresholdKeys.Contains(key) && IsUnchanged(key, threshold, applied)) threshold.Remove(key);
                }
            }
            foreach (var key in saved.Keys.ToArray()) {
                if (!IsSet(key) && !keep.Contains(key) && IsUnchanged(key, saved, Baseline)) saved.Remove(key);
            }
        }

        private static IDictionary<string, object?>? Threshold(IDictionary<string, object?> node) =>
            node.TryGetValue("Threshold", out var value) ? value as IDictionary<string, object?> : null;

        private static bool IsUnchanged(string key, IDictionary<string, object?> current, IDictionary<string, object?> baseline) =>
            current.TryGetValue(key, out var now) == baseline.TryGetValue(key, out var before) && BgInfoJsonTree.AreEqual(now, before);
    }

    private sealed class ReferenceComparer : IEqualityComparer<object> {
        public static readonly ReferenceComparer Instance = new();
        public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);
        public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
    }
}
