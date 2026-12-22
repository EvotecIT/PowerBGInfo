using System.Diagnostics;

namespace PowerBGInfo.Tests;

public sealed class SystemInfoQueryExecutorTests {
    [Fact]
    public async Task StalledQueryIsRefusedOnRepeatWhileOtherQueriesStillRunUntilTheStallLimit() {
        var executor = new SystemInfoQueryExecutor();
        using var release = new ManualResetEventSlim();
        using var exited = new CountdownEvent(SystemInfoQueryExecutor.MaxStalledQueries);
        using var entered = new CountdownEvent(SystemInfoQueryExecutor.MaxStalledQueries);
        string Stall() {
            entered.Signal();
            try { release.Wait(); } finally { exited.Signal(); }
            return "late facts";
        }
        var refusedRan = false;
        string Refused() {
            refusedRan = true;
            return "must not run";
        }
        var timer = Stopwatch.StartNew();
        try {
            Assert.Null(executor.Run("stalled 1", Stall, TimeSpan.FromMilliseconds(100)));
            Assert.Null(await Task.Run(() => executor.Run("stalled 1", Refused, TimeSpan.FromSeconds(30))).WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.Equal("other facts", executor.Run("other", () => "other facts", TimeSpan.FromSeconds(2)));

            for (var index = 2; index <= SystemInfoQueryExecutor.MaxStalledQueries; index++) {
                Assert.Null(executor.Run("stalled " + index, Stall, TimeSpan.FromMilliseconds(100)));
            }
            Assert.Null(await Task.Run(() => executor.Run("other", Refused, TimeSpan.FromSeconds(30))).WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.False(refusedRan, "A refused query must not start.");
            Assert.True(entered.Wait(TimeSpan.FromSeconds(2)), "Each stalled query must reach its worker.");
            Assert.True(timer.Elapsed < TimeSpan.FromSeconds(5), "A stalled provider must not hold its caller.");
        } finally {
            release.Set();
            // Only workers that started can exit; waiting for the others would hide an earlier failure.
            Assert.True(SpinWait.SpinUntil(() => exited.CurrentCount <= entered.CurrentCount, TimeSpan.FromSeconds(2)));
        }

        // The worker clears its stall just after the operation returns.
        string? recovered = null;
        Assert.True(SpinWait.SpinUntil(() => (recovered = executor.Run("stalled 1", () => "recovered", TimeSpan.FromSeconds(2))) != null, TimeSpan.FromSeconds(2)));
        Assert.Equal("recovered", recovered);
    }

    [Fact]
    public void ProviderFailureLeavesUnknownAndReleasesCapacity() {
        var executor = new SystemInfoQueryExecutor();
        Assert.Null(executor.Run<string>("query", () => throw new InvalidOperationException("provider unavailable"), TimeSpan.FromSeconds(2)));
        Assert.Equal("facts", executor.Run("query", () => "facts", TimeSpan.FromSeconds(2)));
    }
}
