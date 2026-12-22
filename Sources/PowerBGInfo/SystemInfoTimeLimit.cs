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

    internal TimeSpan Remaining => TimeSpan.FromTicks(Math.Max(0, Interlocked.Read(ref _remainingTicks)));

    /// <summary>Whether a query was cut short or skipped because the time ran out.</summary>
    internal bool WasReached { get; private set; }

    internal void Spend(TimeSpan elapsed, bool gaveValue) {
        Interlocked.Add(ref _remainingTicks, -elapsed.Ticks);
        if (!gaveValue && Remaining == TimeSpan.Zero) WasReached = true;
    }

    public void Dispose() => Active.Value = _outer;
}
