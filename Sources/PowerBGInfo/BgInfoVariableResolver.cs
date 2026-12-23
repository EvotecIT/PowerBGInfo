using System.Globalization;
using System.IO;

namespace PowerBGInfo;

internal static partial class BgInfoVariableResolver {
    public static IReadOnlyList<BgInfoEntry> ExpandEntries(BgInfoConfiguration configuration, BgInfoTextResolver? text = null) {
        if (configuration == null) throw new ArgumentNullException(nameof(configuration));

        var variableValues = ResolveVariables(configuration.Variables);
        return ExpandEntries(configuration, variableValues, text);
    }

    internal static IReadOnlyList<BgInfoEntry> ExpandEntries(BgInfoConfiguration configuration, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string>>> variableValues, BgInfoTextResolver? text = null) {
        if (configuration == null) throw new ArgumentNullException(nameof(configuration));

        text ??= new BgInfoTextResolver();
        var entries = new List<BgInfoEntry>();
        for (var index = 0; index < configuration.Entries.Count; index++) {
            var entry = configuration.Entries[index];
            var path = $"Entries[{index}]";
            if (string.IsNullOrWhiteSpace(entry.ForEach)) {
                entries.Add(ResolveEntry(entry, text, path));
                continue;
            }

            if (!variableValues.TryGetValue(entry.ForEach!, out var items)) {
                throw new InvalidOperationException($"Unknown BGInfo variable '{entry.ForEach}'.");
            }

            foreach (var item in items) {
                entries.Add(ExpandEntry(entry, item, text, path));
            }
        }

        return entries;
    }

    internal static Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string>>> ResolveVariables(IEnumerable<BgInfoVariable> variables) {
        var resolved = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in variables) {
            if (string.IsNullOrWhiteSpace(variable.Name)) {
                continue;
            }

            resolved[variable.Name] = ResolveVariable(variable);
        }

        return resolved;
    }

    /// <summary>One made-up item per variable, to check repeated entries without the volumes they are written for.</summary>
    internal static IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string>>> SampleVariables(IEnumerable<BgInfoVariable> variables) {
        var samples = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in variables) {
            if (!string.IsNullOrWhiteSpace(variable.Name)) samples[variable.Name] = new[] { DescribeVolume(0, "C:\\", "System", "NTFS", DriveType.Fixed, 2, 1) };
        }
        return samples;
    }

    internal static IReadOnlyList<IReadOnlyDictionary<string, string>> ResolveVariable(BgInfoVariable variable) {
        if (variable == null) throw new ArgumentNullException(nameof(variable));

        return variable.Provider switch {
            BgInfoVariableProvider.Volumes => ResolveVolumes(variable.Argument),
            _ => Array.Empty<IReadOnlyDictionary<string, string>>()
        };
    }

    /// <summary>Fills an entry that is not repeated. Its built-in value becomes the text to draw.</summary>
    private static BgInfoEntry ResolveEntry(BgInfoEntry entry, BgInfoTextResolver text, string path) {
        var resolved = CloneEntry(entry);
        resolved.Name = text.Text(entry.Name, path + ".Name");
        if (entry.Type != BgInfoEntryType.Value) return resolved;
        if (!string.IsNullOrWhiteSpace(entry.BuiltinValue)) {
            resolved.Value = text.Builtin(entry.BuiltinValue!, path + ".BuiltinValue");
            resolved.BuiltinValue = null;
        } else if (entry.Value != null) {
            resolved.Value = text.Text(entry.Value, path + ".Value");
        }
        return resolved;
    }

    private static BgInfoEntry ExpandEntry(BgInfoEntry entry, IReadOnlyDictionary<string, string> context, BgInfoTextResolver text, string path) {
        var expanded = CloneEntry(entry);
        expanded.ForEach = null;
        expanded.Name = text.Text(entry.Name, path + ".Name", context);
        if (entry.Type == BgInfoEntryType.Value) {
            expanded.Value = text.Text(entry.Value, path + ".Value", context);
            expanded.BuiltinValue = null;
        }
        return expanded;
    }

    private static BgInfoEntry CloneEntry(BgInfoEntry entry) {
        return new BgInfoEntry {
            Type = entry.Type,
            Name = entry.Name,
            Value = entry.Value,
            BuiltinValue = entry.BuiltinValue,
            ForEach = entry.ForEach,
            Color = entry.Color,
            FontSize = entry.FontSize,
            FontScale = entry.FontScale,
            Role = entry.Role,
            FontFamilyName = entry.FontFamilyName,
            Bold = entry.Bold,
            FontWeight = entry.FontWeight,
            Italic = entry.Italic,
            Underline = entry.Underline,
            UnderlineStyle = entry.UnderlineStyle,
            StrikethroughStyle = entry.StrikethroughStyle,
            Baseline = entry.Baseline,
            TextCase = entry.TextCase,
            ValueColor = entry.ValueColor,
            ValueFontSize = entry.ValueFontSize,
            ValueFontFamilyName = entry.ValueFontFamilyName,
            ValueBold = entry.ValueBold,
            ValueFontWeight = entry.ValueFontWeight,
            ValueItalic = entry.ValueItalic,
            ValueUnderline = entry.ValueUnderline,
            ValueUnderlineStyle = entry.ValueUnderlineStyle,
            ValueStrikethroughStyle = entry.ValueStrikethroughStyle,
            ValueBaseline = entry.ValueBaseline,
            ValueTextCase = entry.ValueTextCase
        };
    }

    private static IReadOnlyList<IReadOnlyDictionary<string, string>> ResolveVolumes(string? argument) {
        var values = new List<IReadOnlyDictionary<string, string>>();
        IEnumerable<DriveInfo> drives = DriveInfo.GetDrives().Where(drive => drive.IsReady);
        var driveFilter = NormalizeVolumeIdentity(argument);
        if (!string.IsNullOrWhiteSpace(driveFilter)) {
            drives = drives.Where(drive => string.Equals(NormalizeVolumeIdentity(drive.Name), driveFilter, BgInfoPaths.Comparison));
        }

        int index = 0;
        foreach (var drive in drives) {
            ulong totalSize;
            ulong freeSpace;
            try {
                totalSize = (ulong)drive.TotalSize;
                freeSpace = (ulong)drive.AvailableFreeSpace;
            } catch {
                continue;
            }

            values.Add(DescribeVolume(index, drive.Name, drive.VolumeLabel, drive.DriveFormat, drive.DriveType, totalSize, freeSpace));
            index++;
        }

        return values;
    }

    private static IReadOnlyDictionary<string, string> DescribeVolume(int index, string name, string? label, string? format, DriveType type, ulong totalSize, ulong freeSpace) {
        ulong usedSpace = totalSize > freeSpace ? totalSize - freeSpace : 0;
        double freePercent = totalSize > 0 ? (double)freeSpace / totalSize * 100d : 0d;
        double usedPercent = totalSize > 0 ? (double)usedSpace / totalSize * 100d : 0d;
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            ["Index"] = index.ToString(CultureInfo.CurrentCulture),
            ["DriveLetter"] = System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows) ? NormalizeDriveLetter(name) ?? string.Empty : string.Empty,
            ["DriveRoot"] = name,
            ["Name"] = name,
            ["VolumeLabel"] = label ?? string.Empty,
            ["DriveFormat"] = format ?? string.Empty,
            ["DriveType"] = type.ToString(),
            ["TotalSize"] = FormatBytes(totalSize),
            ["TotalSizeBytes"] = totalSize.ToString(CultureInfo.CurrentCulture),
            ["SizeRemaining"] = FormatBytes(freeSpace),
            ["SizeRemainingBytes"] = freeSpace.ToString(CultureInfo.CurrentCulture),
            ["FreeSpace"] = FormatBytes(freeSpace),
            ["FreeSpaceBytes"] = freeSpace.ToString(CultureInfo.CurrentCulture),
            ["UsedSpace"] = FormatBytes(usedSpace),
            ["UsedSpaceBytes"] = usedSpace.ToString(CultureInfo.CurrentCulture),
            ["FreePercent"] = freePercent.ToString("0.##", CultureInfo.CurrentCulture),
            ["UsedPercent"] = usedPercent.ToString("0.##", CultureInfo.CurrentCulture)
        };
    }

    private static string FormatBytes(ulong value) {
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
        double size = value;
        int unitIndex = 0;
        while (size >= 1024d && unitIndex < units.Length - 1) {
            size /= 1024d;
            unitIndex++;
        }

        return $"{size.ToString(size >= 100d || unitIndex == 0 ? "0" : "0.##", CultureInfo.CurrentCulture)} {units[unitIndex]}";
    }

    internal static string? NormalizeVolumeIdentity(string? drive) {
        if (string.IsNullOrWhiteSpace(drive)) return null;
        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)) return NormalizeDriveLetter(drive);
        var authoredPath = drive!.Trim();
        string path;
        try { path = BgInfoPaths.GetIdentity(authoredPath); }
        catch (IOException) {
            // Volume filtering is read-only; inaccessible directory listings must
            // not abort a render. Image ownership keeps its separate fail-closed rule.
            path = Path.GetFullPath(authoredPath);
        }
        return path.Length > 1 ? path.TrimEnd(Path.DirectorySeparatorChar) : path;
    }

    private static string? NormalizeDriveLetter(string? drive) {
        if (drive == null) {
            return null;
        }

        if (string.IsNullOrWhiteSpace(drive)) {
            return null;
        }

        var safeDrive = drive.Trim();
        if (safeDrive.Length == 0) {
            return null;
        }

        return safeDrive[0].ToString().ToUpperInvariant();
    }
}
