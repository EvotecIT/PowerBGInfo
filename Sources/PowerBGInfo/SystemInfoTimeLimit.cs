using System;
using System.Threading;

namespace PowerBGInfo;

/// <summary>
/// Limits the time one run spends on system queries altogether. Each query has its own limit, but many slow
/// ones would still add up while a user waits to sign in. Queries started after the limit give no value.
/// </summary>
internal sealed class SystemInfoTimeLimit : IDisposable {
    /// <summary>Room for the queries that may stall before WMI counts as unavailable, and for the working ones.</summary>
    internal static readonly TimeSpan PerRun = TimeSpan.FromSeconds(15);

    // Waits can end slightly early. A leftover this short is no use to a query and must not start one.
    private static readonly long UnusableTicks = TimeSpan.FromMilliseconds(50).Ticks;

    private static readonly AsyncLocal<SystemInfoTimeLimit?> Active = new();
    private readonly SystemInfoTimeLimit? _outer;
    private long _remainingTicks;

    public SystemInfoTimeLimit(TimeSpan total) {
        _remainingTicks = total.Ticks;
        _outer = Active.Value;
        Active.Value = this;
    }

    /// <summary>The limit that applies to the calling code, if any.</summary>
    internal static SystemInfoTimeLimit? Current => Active.Value;

    internal TimeSpan Remaining {
        get {
            var ticks = Interlocked.Read(ref _remainingTicks);
            return ticks > UnusableTicks ? TimeSpan.FromTicks(ticks) : TimeSpan.Zero;
        }
    }

    /// <summary>Whether a query was cut short or skipped because the time ran out.</summary>
    internal bool WasReached { get; private set; }

    internal void Spend(TimeSpan elapsed, bool gaveValue) {
        Interlocked.Add(ref _remainingTicks, -elapsed.Ticks);
        if (!gaveValue && Remaining == TimeSpan.Zero) WasReached = true;
    }

    public void Dispose() => Active.Value = _outer;
}
