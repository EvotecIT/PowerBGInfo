using System.Text.RegularExpressions;

namespace PowerBGInfo;

/// <summary>
/// Fills {{Name}} placeholders with built-in values for one generation. Each value is read once,
/// and each unknown name is reported once with the place it was found.
/// </summary>
internal sealed class BgInfoTextResolver {
    private static readonly Regex Placeholder = new(@"\{\{\s*(?<name>[A-Za-z0-9_]+)\s*\}\}", RegexOptions.Compiled);
    // Mermaid draws a hexagon for id{{text}}, so outside a label a placeholder cannot directly follow an identifier.
    private static readonly Regex MermaidPlaceholder = new(@"(?<![\w-])\{\{\s*(?<name>[A-Za-z0-9_]+)\s*\}\}", RegexOptions.Compiled);
    private static readonly Regex MermaidLabel = new(@"""[^""\r\n]*""|\[[^\[\]""\r\n]*\]|\([^()""\r\n]*\)|\|[^|""\r\n]*\|", RegexOptions.Compiled);
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly Action<string>? _warning;
    private readonly Func<string, string> _readValue;

    /// <param name="warning">Receives a message for each unknown name.</param>
    /// <param name="readValue">Supplies the values; the default reads them from this computer.</param>
    public BgInfoTextResolver(Action<string>? warning = null, Func<string, string>? readValue = null) {
        _warning = warning;
        _readValue = readValue ?? SystemInfoProvider.GetValue;
    }

    /// <summary>Reads a built-in value, reporting a name that does not exist.</summary>
    public string Builtin(string name, string path) {
        name = name.Trim();
        if (!SystemInfoProvider.IsBuiltin(name)) {
            Report($"{path}: '{name}' is not a built-in value.{BgInfoNameSuggestion.For(name, SystemInfoProvider.BuiltinNames)}");
        }
        return Read(name);
    }

    /// <summary>Fills known placeholders. Unknown ones are reported and stay as written, or become empty in a repeated entry.</summary>
    public string Text(string? text, string path, IReadOnlyDictionary<string, string>? item = null) =>
        Replace(Placeholder, text, path, item);

    private string Mermaid(string text, string path) {
        var result = new System.Text.StringBuilder();
        var position = 0;
        foreach (Match label in MermaidLabel.Matches(text)) {
            result.Append(Replace(MermaidPlaceholder, text.Substring(position, label.Index - position), path, null));
            result.Append(Text(label.Value, path));
            position = label.Index + label.Length;
        }
        return result.Append(Replace(MermaidPlaceholder, text.Substring(position), path, null)).ToString();
    }

    private string Replace(Regex pattern, string? text, string path, IReadOnlyDictionary<string, string>? item) {
        if (string.IsNullOrEmpty(text) || text!.IndexOf("{{", StringComparison.Ordinal) < 0) return text ?? string.Empty;
        return pattern.Replace(text, match => {
            var name = match.Groups["name"].Value;
            if (item != null && item.TryGetValue(name, out var value)) return value;
            if (SystemInfoProvider.IsBuiltin(name)) return Read(name);
            var known = item == null ? SystemInfoProvider.BuiltinNames : item.Keys.Concat(SystemInfoProvider.BuiltinNames);
            Report($"{path}: '{match.Value}' is not a known value.{BgInfoNameSuggestion.For(name, known)}");
            return item == null ? match.Value : string.Empty;
        });
    }

    private string Read(string name) {
        if (!_values.TryGetValue(name, out var value)) _values[name] = value = _readValue(name);
        return value;
    }

    private void Report(string message) {
        if (_reported.Add(message)) _warning?.Invoke(message);
    }

    /// <summary>
    /// Fills the text of charts, topologies, canvases and widgets until the result is disposed.
    /// The authored text comes back afterwards, so a configuration can be saved or rendered again.
    /// </summary>
    public IDisposable Fill(BgInfoConfiguration config) {
        var scope = new FilledText(this);
        try {
            for (var i = 0; i < config.Charts.Count; i++) FillChart(scope, config.Charts[i], $"Charts[{i}]");
            for (var i = 0; i < config.Topologies.Count; i++) FillTopology(scope, config.Topologies[i], $"Topologies[{i}]");
            for (var i = 0; i < config.VisualCanvases.Count; i++) FillCanvas(scope, config.VisualCanvases[i], $"VisualCanvases[{i}]");
            for (var i = 0; i < config.Widgets.Count; i++) {
                if (config.Widgets[i] != null) FillWidget(scope, config.Widgets[i], $"Widgets[{i}]");
            }
            return scope;
        } catch {
            scope.Dispose();
            throw;
        }
    }

    private static void FillChart(FilledText scope, BgInfoChart chart, string path) {
        scope.Set(chart.Title, value => chart.Title = value, path + ".Title");
        scope.Set(chart.ValueSuffix, value => chart.ValueSuffix = value, path + ".ValueSuffix");
        scope.Set(chart.DonutCenterValue, value => chart.DonutCenterValue = value, path + ".DonutCenterValue");
        scope.Set(chart.DonutCenterLabel, value => chart.DonutCenterLabel = value, path + ".DonutCenterLabel");
        if (chart.Labels is not { Count: > 0 }) return;
        var labels = chart.Labels.ToArray();
        scope.SetAll(labels, path + ".Labels");
        scope.Swap(chart.Labels, labels, value => chart.Labels = value);
    }

    private static void FillTopology(FilledText scope, BgInfoTopology topology, string path) {
        scope.Set(topology.Title, value => topology.Title = value, path + ".Title");
        scope.Set(topology.Subtitle, value => topology.Subtitle = value, path + ".Subtitle");
        for (var i = 0; i < topology.Groups.Count; i++) {
            var group = topology.Groups[i];
            scope.Set(group.Label, value => group.Label = value, $"{path}.Groups[{i}].Label");
            scope.Set(group.Subtitle, value => group.Subtitle = value, $"{path}.Groups[{i}].Subtitle");
        }
        for (var i = 0; i < topology.Nodes.Count; i++) {
            var node = topology.Nodes[i];
            scope.Set(node.Label, value => node.Label = value, $"{path}.Nodes[{i}].Label");
            scope.Set(node.Subtitle, value => node.Subtitle = value, $"{path}.Nodes[{i}].Subtitle");
            scope.Set(node.Badge, value => node.Badge = value, $"{path}.Nodes[{i}].Badge");
        }
        for (var i = 0; i < topology.Edges.Count; i++) {
            var edge = topology.Edges[i];
            scope.Set(edge.Label, value => edge.Label = value, $"{path}.Edges[{i}].Label");
        }
    }

    private static void FillCanvas(FilledText scope, BgInfoVisualCanvas canvas, string path) {
        scope.Set(canvas.Title, value => canvas.Title = value, path + ".Title");
        scope.Set(canvas.Subtitle, value => canvas.Subtitle = value, path + ".Subtitle");
        scope.Set(canvas.HeroBadgeText, value => canvas.HeroBadgeText = value, path + ".HeroBadgeText");
        for (var i = 0; i < canvas.Features.Count; i++) {
            var feature = canvas.Features[i];
            scope.Set(feature.Icon, value => feature.Icon = value, $"{path}.Features[{i}].Icon");
            scope.Set(feature.Label, value => feature.Label = value, $"{path}.Features[{i}].Label");
        }
        for (var i = 0; i < canvas.Tiles.Count; i++) {
            var tile = canvas.Tiles[i];
            scope.Set(tile.Icon, value => tile.Icon = value, $"{path}.Tiles[{i}].Icon");
            scope.Set(tile.Label, value => tile.Label = value, $"{path}.Tiles[{i}].Label");
            scope.Set(tile.Value, value => tile.Value = value, $"{path}.Tiles[{i}].Value");
            scope.Set(tile.Detail, value => tile.Detail = value, $"{path}.Tiles[{i}].Detail");
        }
    }

    private static void FillWidget(FilledText scope, BgInfoWidget widget, string path) {
        scope.Set(widget.Title, value => widget.Title = value, path + ".Title");
        scope.Set(widget.Note, value => widget.Note = value, path + ".Note");
        switch (widget) {
            case BgInfoMetricWidget metric:
                scope.Set(metric.Label, value => metric.Label = value, path + ".Label");
                scope.Set(metric.Value, value => metric.Value = value, path + ".Value");
                scope.Set(metric.Unit, value => metric.Unit = value, path + ".Unit");
                scope.Set(metric.Trend, value => metric.Trend = value, path + ".Trend");
                scope.Set(metric.Caption, value => metric.Caption = value, path + ".Caption");
                scope.Set(metric.Symbol, value => metric.Symbol = value, path + ".Symbol");
                break;
            case BgInfoTableWidget table:
                var statusColumn = string.IsNullOrWhiteSpace(table.StatusColumn) ? -1
                    : table.Columns.FindIndex(name => string.Equals(name, table.StatusColumn, StringComparison.OrdinalIgnoreCase));
                var authoredHeaders = table.Columns.ToArray();
                scope.SetAll(table.Columns, path + ".Columns");
                scope.Set(table.StatusColumn, value => table.StatusColumn = value, path + ".StatusColumn");
                if (statusColumn >= 0 && !table.Columns.SequenceEqual(authoredHeaders)) {
                    // The status column is found by its header, so filling headers must not leave it blank or the same as another one.
                    var name = string.IsNullOrWhiteSpace(table.Columns[statusColumn]) ? SystemInfoProvider.Unknown : table.Columns[statusColumn];
                    var others = table.Columns.Where((_, index) => index != statusColumn).ToArray();
                    var header = name;
                    for (var number = 2; others.Contains(header, StringComparer.OrdinalIgnoreCase); number++) header = $"{name} {number}";
                    scope.Swap(table.Columns[statusColumn], header, value => table.Columns[statusColumn] = value);
                    scope.Swap(table.StatusColumn, header, value => table.StatusColumn = value);
                }
                var statuses = new Dictionary<string[], BgInfoStatus>();
                for (var i = 0; i < table.Rows.Count; i++) {
                    if (table.Rows[i] is not { } row) continue;
                    // A cell written like a status word keeps that word's status, even if another word has the same value.
                    if (statusColumn >= 0 && statusColumn < row.Length && table.StatusMap.TryGetValue(row[statusColumn]?.Trim() ?? string.Empty, out var status)) statuses[row] = status;
                }
                // Filled after every status is read, because the same row can be listed more than once.
                for (var i = 0; i < table.Rows.Count; i++) {
                    if (table.Rows[i] is { } row) scope.SetAll(row, $"{path}.Rows[{i}]");
                }
                scope.Swap(table.RowStatuses, statuses, value => table.RowStatuses = value);
                scope.SetKeys(table.StatusMap, path + ".StatusMap");
                break;
            case BgInfoListWidget list:
                for (var i = 0; i < list.Items.Count; i++) {
                    var item = list.Items[i];
                    scope.Set(item.Text, value => item.Text = value, $"{path}.Items[{i}].Text");
                    scope.Set(item.Value, value => item.Value = value, $"{path}.Items[{i}].Value");
                }
                break;
            case BgInfoTimelineWidget timeline:
                for (var i = 0; i < timeline.Items.Count; i++) {
                    var item = timeline.Items[i];
                    scope.Set(item.Lane, value => item.Lane = value, $"{path}.TimelineItems[{i}].Lane");
                    scope.Set(item.Label, value => item.Label = value, $"{path}.TimelineItems[{i}].Label");
                    scope.Set(item.Category, value => item.Category = value, $"{path}.TimelineItems[{i}].Category");
                }
                break;
            case BgInfoTreemapWidget treemap:
                scope.Set(treemap.ValueSuffix, value => treemap.ValueSuffix = value, path + ".ValueSuffix");
                for (var i = 0; i < treemap.Items.Count; i++) {
                    var item = treemap.Items[i];
                    scope.Set(item.Name, value => item.Name = value, $"{path}.TreemapItems[{i}].Name");
                    scope.Set(item.Group, value => item.Group = value, $"{path}.TreemapItems[{i}].Group");
                }
                break;
            case BgInfoMermaidWidget mermaid:
                scope.Set(mermaid.Definition, value => mermaid.Definition = value, path + ".Definition", mermaid: true);
                break;
            case BgInfoQrCodeWidget qr:
                var hadText = !string.IsNullOrWhiteSpace(qr.Text);
                scope.Set(qr.Text, value => qr.Text = value, path + ".Text");
                // An empty code cannot be drawn, and one missing value must not stop the wallpaper.
                if (hadText && string.IsNullOrWhiteSpace(qr.Text)) scope.Swap(qr.Text, SystemInfoProvider.Unknown, value => qr.Text = value);
                scope.Set(qr.Caption, value => qr.Caption = value, path + ".Caption");
                break;
        }
    }

    private sealed class FilledText : IDisposable {
        private readonly BgInfoTextResolver _resolver;
        private readonly Stack<Action> _restore = new();

        public FilledText(BgInfoTextResolver resolver) => _resolver = resolver;

        public void Set(string? text, Action<string> assign, string path, bool mermaid = false) {
            if (text == null) return;
            var filled = mermaid ? _resolver.Mermaid(text, path) : _resolver.Text(text, path);
            if (!string.Equals(filled, text, StringComparison.Ordinal)) Swap(text, filled, assign);
        }

        public void SetAll(IList<string> values, string path) {
            for (var i = 0; i < values.Count; i++) {
                var index = i;
                Set(values[i], value => values[index] = value, $"{path}[{i}]");
            }
        }

        /// <summary>Fills keys, so they still match cells that were filled with the same value.</summary>
        public void SetKeys<T>(IDictionary<string, T> values, string path) {
            foreach (var pair in values.ToArray()) {
                var key = _resolver.Text(pair.Key, path);
                // A value this computer does not provide is blank, and tables reject a blank key.
                if (key == pair.Key || string.IsNullOrWhiteSpace(key) || values.ContainsKey(key)) continue;
                values.Add(key, pair.Value);
                _restore.Push(() => values.Remove(key));
            }
        }

        public void Swap<T>(T original, T replacement, Action<T> assign) {
            _restore.Push(() => assign(original));
            assign(replacement);
        }

        public void Dispose() {
            while (_restore.Count > 0) _restore.Pop()();
        }
    }
}
