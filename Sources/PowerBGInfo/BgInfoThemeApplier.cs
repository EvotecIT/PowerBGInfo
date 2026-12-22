namespace PowerBGInfo;

/// <summary>
/// Fills settings from a theme wherever the author left them out. The cmdlets and JSON files share these rules;
/// <c>isSet</c> answers for a parameter name or JSON key, which are spelled the same.
/// </summary>
internal static class BgInfoThemeApplier {
    /// <summary>Widget text is this much larger than the ChartForgeX default, so it reads at desktop distance.</summary>
    internal const double DefaultContentScale = 1.3d;

    public static void Apply(BgInfoConfiguration config, BgInfoTheme theme, Func<string, bool> isSet) {
        if (!isSet(nameof(config.Color))) config.Color = theme.Muted;
        if (!isSet(nameof(config.ValueColor))) config.ValueColor = theme.Ink;
        if (!isSet(nameof(config.FontFamilyName))) config.FontFamilyName = theme.FontFamilyName;
        if (!isSet(nameof(config.ValueFontFamilyName))) config.ValueFontFamilyName = theme.FontFamilyName;
        if (!isSet(nameof(config.FontSize))) config.FontSize = theme.FontSize;
        if (!isSet(nameof(config.ValueFontSize))) config.ValueFontSize = theme.FontSize;
        if (!isSet(nameof(config.SpaceBetweenLines))) config.SpaceBetweenLines = theme.LineSpacing;
        if (!isSet(nameof(config.SpaceBetweenColumns))) config.SpaceBetweenColumns = theme.ColumnSpacing;
        if (!isSet(nameof(config.SpaceX))) config.SpaceX = theme.MarginX;
        if (!isSet(nameof(config.SpaceY))) config.SpaceY = theme.MarginY;
    }

    public static void Apply(BgInfoChart chart, BgInfoTheme theme, Func<string, bool> isSet) {
        if (!isSet(nameof(chart.ThemeMode))) chart.ThemeMode = theme.Mode;
        if (!isSet(nameof(chart.BackgroundColor))) chart.BackgroundColor = theme.Surface;
        if (!isSet(nameof(chart.BorderColor))) chart.BorderColor = theme.SurfaceBorder;
        if (!isSet(nameof(chart.CornerRadius))) chart.CornerRadius = theme.CornerRadius;
        if (!isSet(nameof(chart.Padding))) chart.Padding = theme.Padding;
        if (!isSet(nameof(chart.TitleColor)) && !isSet(nameof(chart.TextColor))) chart.TitleColor = theme.Muted;
        if (!isSet(nameof(chart.ValueColor)) && !isSet(nameof(chart.TextColor))) chart.ValueColor = theme.Ink;
        if (!isSet(nameof(chart.TitleFontSize))) chart.TitleFontSize = theme.TitleFontSize;
        if (!isSet(nameof(chart.ValueFontSize))) chart.ValueFontSize = theme.TitleFontSize;
        if (!isSet(nameof(chart.TitleFontWeight)) && !isSet(nameof(chart.TitleBold))) chart.TitleFontWeight = theme.TitleFontWeight;
        if (!isSet(nameof(chart.TitleTextCase))) chart.TitleTextCase = theme.TitleTextCase;
        if (!isSet(nameof(chart.GridColor))) chart.GridColor = theme.GridColor;
        if (!isSet(nameof(chart.FontFamilyName))) chart.FontFamilyName = theme.FontFamilyName;
        // Thresholds pick the series color, so the theme accent only fills in without them.
        if (!isSet(nameof(chart.LineColor)) && chart.Threshold == null) chart.LineColor = theme.Accent;
        if (!isSet(nameof(chart.Palette)) && chart.Kind is BgInfoChartKind.Pie or BgInfoChartKind.Donut) {
            chart.Palette = new[] { theme.Accent, theme.SecondaryAccent, theme.Info, theme.Ok, theme.Warning, theme.Critical, theme.Muted };
        }
    }

    public static void Apply(BgInfoTopology topology, BgInfoTheme theme, Func<string, bool> isSet) {
        if (!isSet(nameof(topology.Theme))) topology.Theme = theme.Mode.ToString();
        if (!isSet(nameof(topology.Accent))) topology.Accent = theme.Accent;
        if (!isSet(nameof(topology.FontFamilyName))) topology.FontFamilyName = theme.FontFamilyName;
        if (!isSet(nameof(topology.BackgroundColor))) topology.BackgroundColor = theme.Surface;
        if (!isSet(nameof(topology.BorderColor))) topology.BorderColor = theme.SurfaceBorder;
        if (!isSet(nameof(topology.CornerRadius))) topology.CornerRadius = theme.CornerRadius;
        if (!isSet(nameof(topology.Padding))) topology.Padding = theme.Padding;
        if (!isSet(nameof(topology.TitleColor))) topology.TitleColor = theme.Muted;
        if (!isSet(nameof(topology.TitleFontSize))) topology.TitleFontSize = theme.TitleFontSize;
        if (!isSet(nameof(topology.TitleFontWeight))) topology.TitleFontWeight = theme.TitleFontWeight;
        if (!isSet(nameof(topology.TitleTextCase))) topology.TitleTextCase = theme.TitleTextCase;
    }

    /// <summary>Fills tile settings. Showing or hiding the hero is left to the caller, which knows whether hero content was asked for.</summary>
    public static void Apply(BgInfoVisualCanvas visual, BgInfoTheme theme, Func<string, bool> isSet) {
        if (!isSet(nameof(visual.ThemeMode))) visual.ThemeMode = theme.Mode;
        if (!isSet(nameof(visual.FontFamilyName))) visual.FontFamilyName = theme.FontFamilyName;
        if (!isSet(nameof(visual.Accent))) visual.Accent = theme.Accent;
        if (!isSet(nameof(visual.SecondaryAccent))) visual.SecondaryAccent = theme.SecondaryAccent;
        if (!HasStatusColors(isSet)) visual.StatusColors = theme.StatusColors;
        if (!isSet(nameof(visual.TileGlassTop))) visual.TileGlassTop = theme.TileGlassTop;
        if (!isSet(nameof(visual.TileGlassBottom))) visual.TileGlassBottom = theme.TileGlassBottom;
        if (!isSet(nameof(visual.TileLabelColor))) visual.TileLabelColor = theme.Muted;
        if (!isSet(nameof(visual.TileValueColor))) visual.TileValueColor = theme.Ink;
        if (!isSet(nameof(visual.TileDetailColor))) visual.TileDetailColor = theme.Muted;
        if (!isSet(nameof(visual.TileTextScale))) visual.TileTextScale = theme.Scale;
        if (!isSet(nameof(visual.RailMarginX))) visual.RailMarginX = theme.MarginX;
        if (!isSet(nameof(visual.RailMarginY))) visual.RailMarginY = theme.MarginY;
    }

    public static void Apply(BgInfoWidget widget, BgInfoTheme theme, Func<string, bool> isSet) {
        if (!isSet(nameof(widget.Scale))) widget.Scale = ContentScale(widget, theme);
        if (!isSet(nameof(widget.ThemeMode))) widget.ThemeMode = theme.Mode;
        if (!isSet(nameof(widget.BackgroundColor))) widget.BackgroundColor = theme.Surface;
        if (!isSet(nameof(widget.BorderColor))) widget.BorderColor = theme.SurfaceBorder;
        if (!isSet(nameof(widget.CornerRadius))) widget.CornerRadius = theme.CornerRadius;
        if (!isSet(nameof(widget.Padding))) widget.Padding = theme.Padding;
        if (!isSet(nameof(widget.TitleColor))) widget.TitleColor = theme.Muted;
        if (!isSet(nameof(widget.TitleFontSize))) widget.TitleFontSize = theme.TitleFontSize;
        if (!isSet(nameof(widget.TitleFontWeight))) widget.TitleFontWeight = theme.TitleFontWeight;
        if (!isSet(nameof(widget.TitleTextCase))) widget.TitleTextCase = theme.TitleTextCase;
        if (!isSet(nameof(widget.TextColor))) widget.TextColor = theme.Ink;
        if (!isSet(nameof(widget.MutedColor))) widget.MutedColor = theme.Muted;
        if (!isSet(nameof(widget.Accent))) widget.Accent = theme.Accent;
        if (!isSet(nameof(widget.SecondaryAccent))) widget.SecondaryAccent = theme.SecondaryAccent;
        if (!isSet(nameof(widget.FontFamilyName))) widget.FontFamilyName = theme.FontFamilyName;
        if (!HasStatusColors(isSet)) widget.StatusColors = theme.StatusColors;
    }

    /// <summary>Default content scale. Metric values are already large, so only the theme scale applies to them.</summary>
    internal static double ContentScale(BgInfoWidget widget, BgInfoTheme? theme) =>
        Math.Max(1d, Math.Min(4d, (widget is BgInfoMetricWidget ? 1d : DefaultContentScale) * (theme?.Scale ?? 1d)));

    /// <summary>Paints the theme backdrop unless the author chose a color, gradient or image.</summary>
    public static void Apply(BgInfoBackground background, BgInfoTheme theme, Func<string, bool> isSet) {
        if (isSet(nameof(background.Color)) || isSet(nameof(background.GradientStart)) || isSet(nameof(background.GradientEnd)) || isSet(nameof(background.ImagePath))) return;
        var backdrop = theme.CreateBackground();
        background.Color = backdrop.Color;
        background.GradientStart = backdrop.GradientStart;
        background.GradientEnd = backdrop.GradientEnd;
        if (!isSet(nameof(background.GradientAngle))) background.GradientAngle = backdrop.GradientAngle;
        if (!isSet(nameof(background.Pattern))) background.Pattern = backdrop.Pattern;
        if (!isSet(nameof(background.PatternColor))) background.PatternColor = backdrop.PatternColor;
        if (!isSet(nameof(background.PatternSpacing))) background.PatternSpacing = backdrop.PatternSpacing;
        if (isSet(nameof(background.Glows))) return;
        background.Glows.Clear();
        background.Glows.AddRange(backdrop.Glows);
    }

    public static void Apply(BgInfoLayout layout, BgInfoTheme theme, Func<string, bool> isSet) {
        if (!isSet(nameof(layout.MarginX))) layout.MarginX = theme.MarginX;
        if (!isSet(nameof(layout.MarginY))) layout.MarginY = theme.MarginY;
        if (!isSet(nameof(layout.Gap))) layout.Gap = theme.Gap;
    }

    /// <summary>The color of a text role, or null when it needs a theme and there is none.</summary>
    public static ChartForgeX.Primitives.ChartColor? RoleColor(BgInfoTextRole role, BgInfoTheme? theme) {
        var status = theme?.StatusColors ?? BgInfoStatusColors.Default(theme?.Mode ?? BgInfoThemeMode.Dark);
        return role switch {
            BgInfoTextRole.Ink => theme?.Ink,
            BgInfoTextRole.Accent => theme?.Accent,
            BgInfoTextRole.Muted => theme?.Muted,
            BgInfoTextRole.Ok => status.Ok,
            BgInfoTextRole.Warning => status.Warning,
            BgInfoTextRole.Critical => status.Critical,
            BgInfoTextRole.Info => status.Info,
            _ => null
        };
    }

    private static bool HasStatusColors(Func<string, bool> isSet) =>
        isSet("StatusOk") || isSet("StatusWarning") || isSet("StatusCritical") || isSet("StatusInfo");
}
