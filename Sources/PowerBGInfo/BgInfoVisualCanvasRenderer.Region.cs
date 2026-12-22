using System;
using ChartForgeX;
using ChartForgeX.Composition;
using Color = ChartForgeX.Primitives.ChartColor;

namespace PowerBGInfo;

internal static partial class BgInfoVisualCanvasRenderer {
    /// <summary>Tile height and gap for region stacks. They follow the rail defaults for the image height.</summary>
    internal static (double TileHeight, double Gap) ResolveRegionTileMetrics(BgInfoVisualCanvas visual, int outputHeight) {
        // The tile text scale is applied to these defaults later, so the screen size must not count twice.
        var imageHeight = outputHeight / visual.ScreenScale;
        var tileHeight = visual.TileHeight > 0
            ? visual.TileHeight
            : Clamp(ApplyTileHeightPreset(visual.LayoutPreset, imageHeight * 0.092), Math.Min(56, imageHeight * 0.18), Math.Min(140, imageHeight * 0.26));
        var gap = ResolveTileGap(visual, Clamp(ApplyTileGapPreset(visual.LayoutPreset, imageHeight * 0.018), Math.Min(8, imageHeight * 0.02), Math.Min(28, imageHeight * 0.045)));
        return (tileHeight, gap);
    }

    /// <summary>Natural height of a region stack: every tile plus the gaps between them.</summary>
    internal static int MeasureRegionHeight(BgInfoVisualCanvas visual, int imageHeight) {
        var (tileHeight, gap) = ResolveRegionTileMetrics(visual, imageHeight);
        if (visual.Tiles.Count == 0) return 1;
        return (int)Math.Ceiling(MeasureTileStackHeight(visual, visual.Tiles, tileHeight, gap));
    }

    /// <summary>Renders the tiles as one column that fills the region slot, ignoring tile sides and rail offsets.</summary>
    public static BgInfoRasterImage RenderRegion(BgInfoVisualCanvas visual, int width, int height, int imageHeight) {
        if (visual == null) throw new ArgumentNullException(nameof(visual));
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        var (tileHeight, gap) = ResolveRegionTileMetrics(visual, imageHeight);
        var naturalHeight = MeasureRegionHeight(visual, imageHeight);
        var scale = Math.Min(1d, (double)height / naturalHeight);
        var canvas = VisualCanvas.Create(width, height)
            .Title(string.Empty)
            .Theme(BuildTheme(visual)).ThemeMode(visual.ThemeMode.ToChartThemeMode())
            .Style(style => ApplyStyle(style, visual))
            .BackdropStyle(VisualCanvasBackdropStyle.Transparent);

        var y = 0d;
        foreach (var tile in visual.Tiles) {
            var itemHeight = ResolveTileHeight(visual, tile, tileHeight) * scale;
            var itemWidth = tile.Width > 0 ? Math.Min(tile.Width, width) : width;
            canvas.AddInfoTile(0, y, itemWidth, itemHeight,
                Resolve(tile.Icon), Resolve(tile.Label), Resolve(tile.Value),
                Resolve(tile.Detail), ResolveTileAccent(visual, tile), tile.Progress,
                MapSurfaceStyle(tile.SurfaceStyle), MapIconKind(tile.IconKind),
                MapMiniChartKind(tile.MiniChartKind), tile.MiniChartValues,
                tile.MiniChartMaximum, ResolveTextFitPolicy(visual, tile),
                textOptions: new VisualCanvasInfoTileTextOptions(
                    textScale: tile.TextScale ?? visual.TileTextScale,
                    labelFontSize: tile.LabelFontSize,
                    valueFontSize: tile.ValueFontSize,
                    detailFontSize: tile.DetailFontSize));
            y += itemHeight + ResolveTileGap(visual, tile, gap) * scale;
        }

        var image = new BgInfoRasterImage();
        image.Create(string.Empty, width, height, Color.Transparent);
        image.DrawImage(canvas.ToRgbaImage(), 0, 0, width, height);
        return image;
    }
}
