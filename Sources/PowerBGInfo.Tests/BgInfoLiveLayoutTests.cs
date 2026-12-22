using ChartForgeX.Primitives;

namespace PowerBGInfo.Tests;

public sealed class BgInfoLiveLayoutTests : IDisposable {
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "pbg-live-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private const string EveryTextField = """
        {
          "Background": { "Color": "#102030", "Width": 1000, "Height": 700 },
          "Color": "#FFFFFF",
          "Entries": [ { "Name": "On TOKEN" }, { "Name": "Host TOKEN", "Value": "is TOKEN" } ],
          "Charts": [ { "Title": "CPU TOKEN", "Id": "cpu", "Kind": "Bar", "Labels": [ "TOKEN" ], "Values": [ 5 ], "Region": "Bottom" } ],
          "Topologies": [ { "Title": "Map TOKEN", "Region": "Bottom", "Nodes": [ { "Id": "a", "Label": "TOKEN", "X": 20, "Y": 60 } ] } ],
          "VisualCanvases": [ { "Region": "Right", "Tiles": [ { "Label": "TOKEN", "Value": "TOKEN" } ] } ],
          "Widgets": [
            { "Kind": "List", "Title": "TOKEN", "Region": "Left", "Items": [ { "Text": "TOKEN", "Value": "TOKEN" } ] },
            { "Kind": "Table", "Region": "Left", "Columns": [ "Name" ], "Rows": [ [ "TOKEN" ] ] }
          ]
        }
        """;

    [Fact]
    public void PlaceholdersDrawTheSameAsTheirValuesAndStayInTheConfiguration() {
        var live = Load(EveryTextField.Replace("TOKEN", "{{HostName}}"));
        var literal = Load(EveryTextField.Replace("TOKEN", SystemInfoProvider.GetValue("HostName")));
        var authored = PlaceholderCount(live);

        Assert.Equal(Render(literal), Render(live));
        Assert.Equal(13, authored);
        Assert.Equal(authored, PlaceholderCount(live));
    }

    [Fact]
    public void MistakesAreReportedOnceWithTheirPlaceAndAnyLikelyName() {
        var warnings = new List<string>();
        var config = Load("""
            {
              "$schema": "x", "_note": "kept for people", "Colour": "#fff",
              "Theme": "Orchd", "Scale": "Auto",
              "Background": { "Color": "#102030", "Width": 200, "Height": 100 },
              "Entries": [ { "Name": "{{HostNam}} {{HostNam}}", "BuiltinValue": "OSNme", "ValueColor": "rde" } ],
              "Widgets": [ { "Kind": "Mermaid", "Definition": "flowchart LR\n a{{Text}} --> b[\"{{HostNam}}\"]" } ]
            }
            """, warnings);
        Render(config, warnings);

        Assert.Collection(warnings,
            text => Assert.Contains("Colour is not a known setting and is ignored. Did you mean 'Color'?", text),
            text => Assert.StartsWith("Entries[0].ValueColor: 'rde'", text),
            text => Assert.StartsWith("Theme: 'Orchd'", text),
            text => Assert.StartsWith("Entries[0].Name: '{{HostNam}}' is not a known value. Did you mean 'HostName'?", text),
            text => Assert.StartsWith("Entries[0].BuiltinValue: 'OSNme' is not a built-in value. Did you mean 'OSName'?", text),
            text => Assert.StartsWith("Widgets[0].Definition: '{{HostNam}}'", text));
    }

    private static int PlaceholderCount(BgInfoConfiguration config) =>
        BgInfoJsonTree.Write(BgInfoConfigurationJson.ToTree(config)).Split(new[] { "{{HostName}}" }, StringSplitOptions.None).Length - 1;

    private static string Themed(string scale, int width, int height, string root = "") => $$"""
        {
          "Theme": "Orchid", "ThemeMode": "Light", "Scale": {{scale}}, {{root}}
          "Background": { "Width": {{width}}, "Height": {{height}} },
          "Entries": [ { "Name": "Need help?", "FontScale": 3, "Role": "Accent" }, { "Name": "Portal", "Value": "help.contoso.com" } ],
          "Charts": [ { "Title": "CPU", "Values": [ 1, 5, 3 ], "Region": "Bottom", "Threshold": { "Warning": 4 } } ],
          "VisualCanvases": [ { "Region": "Right", "Tiles": [ { "Label": "HOST", "Value": "PC-01" } ] } ],
          "Widgets": [ { "Kind": "List", "Title": "Now", "Region": "Left", "Items": [ { "Text": "One", "Value": "1" } ] } ]
        }
        """;

    [Theory]
    [InlineData(1920, 1080, "1")]
    [InlineData(2880, 1620, "1.5")]
    [InlineData(1080, 1920, "1")]
    [InlineData(3440, 1440, "1.33")]
    public void AutoScaleUsesTheShortSideOfTheOutput(int width, int height, string scale) {
        var auto = Load(Themed("\"Auto\"", width, height));
        var expected = Render(Load(Themed(scale, width, height)));

        Assert.Equal(expected, Render(auto));
        // The same loaded configuration renders again from the same starting point.
        Assert.Equal(expected, Render(auto));
    }

    [Fact]
    public void OneFileKeepsItsProportionsAtFourK() {
        var small = Load(Themed("\"Auto\"", 1920, 1080));
        var large = Load(Themed("\"Auto\"", 3840, 2160));
        large.LiveTheme!.FitTo(large, 3840, 2160);

        var smallSlots = Slots(small, 1920, 1080);
        var largeSlots = Slots(large, 3840, 2160);
        Assert.Equal(2, large.FontSize / small.FontSize, 3);
        Assert.All(smallSlots.Zip(largeSlots, (before, after) => (before, after)), pair => {
            Assert.InRange(pair.after.Width / pair.before.Width, 1.99, 2.01);
            Assert.InRange(pair.after.X / pair.before.X, 1.99, 2.01);
        });
        Assert.InRange((double)BgInfoVisualCanvasRenderer.MeasureRegionHeight(large.VisualCanvases[0], 2160) /
            BgInfoVisualCanvasRenderer.MeasureRegionHeight(small.VisualCanvases[0], 1080), 1.97, 2.03);
    }

    [Fact]
    public void AFixedScaleGrowsTilesWithTheirText() {
        var small = Load(Themed("1", 1920, 1080));
        var large = Load(Themed("2", 1920, 1080));
        foreach (var config in new[] { small, large }) config.LiveTheme!.FitTo(config, 1920, 1080);

        Assert.InRange((double)BgInfoVisualCanvasRenderer.MeasureRegionHeight(large.VisualCanvases[0], 1080) /
            BgInfoVisualCanvasRenderer.MeasureRegionHeight(small.VisualCanvases[0], 1080), 1.97, 2.03);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("\"Auto\"")]
    public void ACanvasWithItsOwnSizeKeepsItsTilesOnALargerWallpaper(string scale) {
        var json = Themed(scale, 1920, 1080).Replace("\"Region\": \"Right\", \"Tiles\"", "\"Width\": 1920, \"Height\": 1080, \"Transparent\": true, \"Tiles\"");
        var config = Load(json);
        var canvas = config.VisualCanvases[0];
        config.LiveTheme!.FitTo(config, 1920, 1080);
        using var small = BgInfoVisualCanvasRenderer.Render(canvas, config, 1920, 1080);
        config.LiveTheme.FitTo(config, 3840, 2160);
        using var large = BgInfoVisualCanvasRenderer.Render(canvas, config, 3840, 2160);

        Assert.Equal(1920, large.Width);
        Assert.Equal(small.ToRgbaImage().Pixels, large.ToRgbaImage().Pixels);
        if (config.LiveTheme.IsAutoScale) return;
        // A fixed scale ignores the wallpaper size in both directions.
        config.LiveTheme.FitTo(config, 1280, 720);
        using var onSmallerScreen = BgInfoVisualCanvasRenderer.Render(canvas, config, 1280, 720);
        Assert.Equal(small.ToRgbaImage().Pixels, onSmallerScreen.ToRgbaImage().Pixels);
    }

    [Fact]
    public void ThresholdValuesAddedInCodeSurviveRenderingAndSaving() {
        var path = Path.Combine(_folder, "threshold.json");
        var config = Load(Themed("\"Auto\"", 3840, 2160));
        config.Charts[0].Threshold!.Critical = 90;
        Render(config);
        BgInfoConfigurationJson.Save(config, path);

        var saved = (IDictionary<string, object?>)((IDictionary<string, object?>)((IList<object?>)BgInfoJsonTree.Parse(File.ReadAllText(path))["Charts"]!)[0]!)["Threshold"]!;
        Assert.Equal(new[] { "Critical", "Warning" }, saved.Where(pair => pair.Value != null).Select(pair => pair.Key).OrderBy(key => key));
    }

    [Theory]
    [InlineData("a[\"PC-{{HostName}}\"]", "a[\"PC-NAME\"]")]
    [InlineData("a[PC-{{HostName}}] -->|on-{{HostName}}| b", "a[PC-NAME] -->|on-NAME| b")]
    [InlineData("a{{HostName}} --> b{{\"PC-{{HostName}}\"}}", "a{{HostName}} --> b{{\"PC-NAME\"}}")]
    public void MermaidLabelsAreFilledAndHexagonsAreNot(string definition, string expected) {
        var config = new BgInfoConfiguration();
        var mermaid = new BgInfoMermaidWidget { Definition = definition };
        config.Widgets.Add(mermaid);
        using (new BgInfoTextResolver().Fill(config)) Assert.Equal(expected.Replace("NAME", SystemInfoProvider.GetValue("HostName")), mermaid.Definition);
        Assert.Equal(definition, mermaid.Definition);
    }

    [Fact]
    public void StatusWordsStillMatchFilledCells() {
        var config = new BgInfoConfiguration();
        var table = new BgInfoTableWidget();
        table.StatusMap["{{HostName}}"] = BgInfoStatus.Critical;
        config.Widgets.Add(table);
        using (new BgInfoTextResolver().Fill(config)) Assert.Equal(BgInfoStatus.Critical, table.StatusMap[SystemInfoProvider.GetValue("HostName")]);
        Assert.Equal(new[] { "{{HostName}}" }, table.StatusMap.Keys);
    }

    [Fact]
    public void AStatusColumnNamedByAnUnavailableValueStillRenders() {
        foreach (var name in SystemInfoProvider.BuiltinNames) {
            var config = new BgInfoConfiguration();
            var table = new BgInfoTableWidget { StatusColumn = "{{" + name + "}}" };
            table.Columns.AddRange(new[] { "Unknown", "{{" + name + "}}" });
            table.Rows.Add(new[] { "DNS", "Active" });
            table.StatusMap["Active"] = BgInfoStatus.Ok;
            config.Widgets.Add(table);
            using (new BgInfoTextResolver().Fill(config)) {
                table.Validate();
                if (SystemInfoProvider.GetValue(name).Length == 0) Assert.Equal("Unknown 2", table.StatusColumn);
            }
            Assert.Equal("{{" + name + "}}", table.Columns[1]);
            Assert.Equal("{{" + name + "}}", table.StatusColumn);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheStatusHeaderStaysApartFromOtherColumns(bool statusIsFilled) {
        var host = SystemInfoProvider.GetValue("HostName");
        var config = new BgInfoConfiguration();
        var (other, status) = statusIsFilled ? (host, "{{HostName}}") : ("{{HostName}}", host);
        var table = new BgInfoTableWidget { StatusColumn = status };
        table.Columns.AddRange(new[] { other, status });
        config.Widgets.Add(table);
        using (new BgInfoTextResolver().Fill(config)) {
            Assert.Equal(new[] { host, host + " 2" }, table.Columns);
            Assert.Equal(host + " 2", table.StatusColumn);
        }
        Assert.Equal(new[] { other, status }, table.Columns);
        Assert.Equal(status, table.StatusColumn);
    }

    [Fact]
    public void CellsKeepTheStatusOfTheWordTheyWereWrittenWith() {
        var host = SystemInfoProvider.GetValue("HostName");
        byte[] Draw(string first, string second, Action<BgInfoTableWidget> map, Action<BgInfoTableWidget>? filled = null) {
            var config = new BgInfoConfiguration();
            var table = new BgInfoTableWidget { StatusColumn = "State", Width = 400, Height = 200 };
            table.Columns.AddRange(new[] { "Name", "State" });
            table.Rows.Add(new[] { "A", first });
            table.Rows.Add(new[] { "B", second });
            map(table);
            config.Widgets.Add(table);
            using (new BgInfoTextResolver().Fill(config)) {
                filled?.Invoke(table);
                using var image = BgInfoWidgetRenderer.Render(table, config, 400, 200);
                return image.ToRgbaImage().Pixels;
            }
        }
        var both = Draw("{{HostName}}", host, table => { table.StatusMap["{{HostName}}"] = BgInfoStatus.Critical; table.StatusMap[host] = BgInfoStatus.Ok; });

        var expected = Draw(host, host, table => table.StatusMap[host] = BgInfoStatus.Info,
            table => table.RowStatuses = new() { [table.Rows[0]] = BgInfoStatus.Critical, [table.Rows[1]] = BgInfoStatus.Ok });
        Assert.Equal(expected, both);
    }

    [Fact]
    public void UnavailableValuesNeverLeaveABlankStatusWord() {
        var config = new BgInfoConfiguration();
        var table = new BgInfoTableWidget();
        foreach (var name in SystemInfoProvider.BuiltinNames) table.StatusMap["{{" + name + "}}"] = BgInfoStatus.Info;
        config.Widgets.Add(table);
        using (new BgInfoTextResolver().Fill(config)) Assert.DoesNotContain(table.StatusMap.Keys, string.IsNullOrWhiteSpace);
    }

    [Fact]
    public void FilledCanvasTextIsDrawnAsItIs() {
        byte[] Draw(string value) {
            var canvas = new BgInfoVisualCanvas();
            canvas.Tiles.Add(new BgInfoVisualCanvasTile { Label = "A", Value = value });
            using var image = BgInfoVisualCanvasRenderer.Render(canvas, new BgInfoConfiguration(), 640, 320);
            return image.ToRgbaImage().Pixels;
        }

        Assert.NotEqual(Draw(SystemInfoProvider.GetValue("HostName")), Draw("{{HostName}}"));
    }

    [Fact]
    public void AValueAddedInCodeIsNotMistakenForAMissingOne() {
        var added = new Dictionary<string, object?> { ["Warning"] = 80 };

        Assert.False(BgInfoJsonTree.AreEqual(added, null));
        Assert.False(BgInfoJsonTree.AreEqual(null, new List<object?>()));
        Assert.True(BgInfoJsonTree.AreEqual(null, null));
    }

    [Fact]
    public void ExplicitSettingsAndLaterChangesOverrideTheThemeAndScale() {
        var config = Load(Themed("\"Auto\"", 3840, 2160, "\"FontSize\": 12, \"ValueColor\": \"#123456\","));
        config.Charts[0].Padding = 3;
        config.LiveTheme!.FitTo(config, 3840, 2160);

        Assert.Equal(12, config.FontSize);
        Assert.Equal(ChartColor.FromHex("#123456"), config.ValueColor);
        Assert.Equal(3, config.Charts[0].Padding);
        Assert.Equal(BgInfoTheme.Create(BgInfoThemePreset.Orchid, BgInfoThemeMode.Light, null, 2).CornerRadius, config.Charts[0].CornerRadius);
    }

    [Fact]
    public void SavingAThemedFileKeepsItLive() {
        var path = Path.Combine(_folder, "saved.json");
        var config = Load(Themed("\"Auto\"", 1280, 720));
        config.Charts[0].Padding = 3;
        BgInfoConfigurationJson.Save(config, path);
        var saved = File.ReadAllText(path);

        Assert.Contains("\"Auto\"", saved);
        Assert.Contains("\"Padding\": 3", saved);
        Assert.DoesNotContain("BackgroundColor", saved);
        Assert.DoesNotContain("\"FontSize\"", saved);
        Assert.DoesNotContain("\"Layout\"", saved);
        Assert.DoesNotContain("WarningColor", saved);
        Assert.Equal(Render(config), Render(BgInfoConfigurationJson.Load(path)));
    }

    [Fact]
    public void SavingKeepsOrdinaryDefaultsThatOverrideTheTheme() {
        var path = Path.Combine(_folder, "defaults.json");
        var config = Load("""
            {
              "Theme": "Orchid", "Scale": 1.23456,
              "Background": { "Pattern": "None", "Glows": [] },
              "Charts": [ { "Values": [ 1 ], "CornerRadius": 0 } ],
              "Topologies": [ { "Padding": 20 } ],
              "VisualCanvases": [ { "TileTextScale": 1, "HeroContentVisible": true } ],
              "Widgets": [ { "Kind": "List", "Scale": 1 }, { "Kind": "List" } ]
            }
            """);
        config.Widgets[1].CornerRadius = 0;
        BgInfoConfigurationJson.Save(config, path);
        var saved = BgInfoConfigurationJson.Load(path);

        Assert.Equal(1.23456, saved.LiveTheme!.Scale);
        Assert.Equal(BgInfoBackgroundPattern.None, saved.Background!.Pattern);
        Assert.Empty(saved.Background.Glows);
        Assert.Equal(0, saved.Charts[0].CornerRadius);
        Assert.Equal(20, saved.Topologies[0].Padding);
        Assert.Equal(1, saved.VisualCanvases[0].TileTextScale);
        Assert.True(saved.VisualCanvases[0].HeroContentVisible);
        Assert.Equal(1, saved.Widgets[0].Scale);
        Assert.Equal(0, saved.Widgets[1].CornerRadius);
        Assert.NotEqual(1, saved.Widgets[1].Scale);
    }

    [Fact]
    public void AFileWithoutAThemeIgnoresScale() {
        var warnings = new List<string>();
        var config = Load("""{ "Scale": 2, "Entries": [ { "Name": "A", "Role": "Critical" }, { "Name": "B", "Role": "Accent" } ] }""", warnings);

        Assert.Equal(new BgInfoConfiguration().FontSize, config.FontSize);
        Assert.NotNull(config.Entries[0].Color);
        Assert.Null(config.Entries[1].Color);
        Assert.Equal(new[] { "Scale only", "Entries[1].Role" }, warnings.Select(text => text.StartsWith("Scale only") ? "Scale only" : text.Split(':')[0]));
    }

    [Fact]
    public void EveryListedBuiltinHasAWindowsValue() {
#pragma warning disable CA1416 // Only the names are read.
        Assert.Equal(SystemInfoProvider.BuiltinNames.OrderBy(name => name), WindowsSystemInfoProvider.HandlerNames.OrderBy(name => name));
#pragma warning restore CA1416
    }

    [Theory]
    [InlineData(" PC-00417 ", "PC-00417")]
    [InlineData("Default string", "Unknown")]
    [InlineData("To Be Filled By O.E.M.", "Unknown")]
    [InlineData("0000000", "Unknown")]
    [InlineData(null, "Unknown")]
    public void ManufacturerFillerIsNotShownAsAnAssetTag(string? firmware, string expected) =>
        Assert.Equal(expected, SystemInfoProvider.FirmwareText(firmware));

    [Theory]
    [InlineData(new byte[] { 0x30, 0xC5, 0x99, 0x00, 0x0A, 0x7C }, "30-C5-99-00-0A-7C")]
    [InlineData(new byte[] { 2, 0, 0, 0, 0, 0 }, "")]
    [InlineData(new byte[] { 0x10, 0, 0, 0, 0, 0 }, "10-00-00-00-00-00")]
    [InlineData(new byte[0], "")]
    public void HiddenOrMissingHardwareAddressesStayEmpty(byte[] address, string expected) =>
        Assert.Equal(expected, PrimaryNetworkAdapter.FormatMac(address));

    private static ChartRect[] Slots(BgInfoConfiguration config, int width, int height) =>
        BgInfoLayoutEngine.Resolve(width, height, config.Layout!, null, new[] {
            new BgInfoLayoutRequest(BgInfoRegion.Left, 0, 0), new BgInfoLayoutRequest(BgInfoRegion.Right, 0, 0), new BgInfoLayoutRequest(BgInfoRegion.Bottom, 0, 0)
        }).ToArray();

    private BgInfoConfiguration Load(string json, List<string>? warnings = null) {
        var path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, json);
        var config = BgInfoConfigurationJson.Load(path, null, warnings == null ? null : warnings.Add);
        config.Target = BgInfoTarget.File;
        config.ConfigurationDirectory = _folder;
        return config;
    }

    private byte[] Render(BgInfoConfiguration config, List<string>? warnings = null) {
        config.Target = BgInfoTarget.File;
        // Charts append to a history beside the output, so each render gets its own folder.
        config.ConfigurationDirectory = Path.Combine(_folder, Guid.NewGuid().ToString("N"));
        var generator = new BgInfoGenerator(new ImageService(), new FakeWallpaperService());
        if (warnings != null) generator.Warning = warnings.Add;
        return File.ReadAllBytes(generator.Generate(config));
    }
}
