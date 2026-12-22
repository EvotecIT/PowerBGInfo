namespace PowerBGInfo;

/// <summary>Finds the known name closest to a misspelled one, for warnings.</summary>
internal static class BgInfoNameSuggestion {
    /// <summary>Returns " Did you mean 'X'?" when a known name is close enough, otherwise an empty string.</summary>
    internal static string For(string name, IEnumerable<string> known) {
        string? best = null;
        var bestDistance = Math.Max(1, name.Length / 3) + 1;
        foreach (var candidate in known) {
            var distance = Distance(name.ToUpperInvariant(), candidate.ToUpperInvariant());
            if (distance >= bestDistance) continue;
            best = candidate;
            bestDistance = distance;
        }
        return best == null ? string.Empty : $" Did you mean '{best}'?";
    }

    private static int Distance(string left, string right) {
        var previous = Enumerable.Range(0, right.Length + 1).ToArray();
        for (var i = 1; i <= left.Length; i++) {
            var current = new int[right.Length + 1];
            current[0] = i;
            for (var j = 1; j <= right.Length; j++) {
                var replace = previous[j - 1] + (left[i - 1] == right[j - 1] ? 0 : 1);
                current[j] = Math.Min(replace, Math.Min(previous[j], current[j - 1]) + 1);
            }
            previous = current;
        }
        return previous[right.Length];
    }
}
