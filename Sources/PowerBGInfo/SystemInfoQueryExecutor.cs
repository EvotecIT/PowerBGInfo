using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace PowerBGInfo;

/// <summary>
/// Isolates blocking WMI setup and cleanup from the caller's deadline. A query that overruns gives up
/// its slot, so other queries still run; the same query fails at once until the overrun one finishes.
/// </summary>
internal sealed class SystemInfoQueryExecutor {
    /// <summary>With this many different queries stalled, WMI itself is treated as unavailable.</summary>
    internal const int MaxStalledQueries = 2;

    private readonly SemaphoreSlim _capacity = new(1, 1);
    private readonly object _gate = new();
    private readonly HashSet<string> _stalled = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Runs an operation within the time limit, or returns null when it fails, overruns or cannot start.</summary>
    /// <param name="key">Identifies the query, so only a repeat of a stalled query is refused.</param>
    /// <param name="operation">The blocking work.</param>
    /// <param name="timeout">Limit for waiting and running together. A shorter remaining <see cref="SystemInfoTimeLimit"/> wins.</param>
    internal T? Run<T>(string key, Func<T> operation, TimeSpan timeout) where T : class {
        if (SystemInfoTimeLimit.Current is not { } total) return RunWithin(key, operation, timeout);
        var timer = Stopwatch.StartNew();
        var result = RunWithin(key, operation, total.Remaining < timeout ? total.Remaining : timeout);
        total.Spend(timer.Elapsed, result != null);
        return result;
    }

    private T? RunWithin<T>(string key, Func<T> operation, TimeSpan timeout) where T : class {
        if (timeout <= TimeSpan.Zero) return null;
        var timer = Stopwatch.StartNew();
        if (IsRefused(key)) return null;
        if (!_capacity.Wait(timeout)) return null;
        // Another caller may have stalled this query while we waited for the slot.
        if (IsRefused(key) || timer.Elapsed >= timeout) {
            _capacity.Release();
            return null;
        }
        var completion = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var overran = false;
        var worker = new Thread(() => {
            T? result = null;
            try {
                result = operation();
            } catch {
                // Unavailable namespaces, permissions and provider failures leave facts unknown.
            } finally {
                lock (_gate) {
                    if (overran) _stalled.Remove(key);
                    else _capacity.Release();
                    completion.SetResult(result);
                }
            }
        }) { IsBackground = true, Name = "PowerBGInfo WMI query" };
        try {
            worker.Start();
        } catch {
            _capacity.Release();
            return null;
        }
        var remaining = timeout - timer.Elapsed;
        if (remaining > TimeSpan.Zero && completion.Task.Wait(remaining)) return completion.Task.Result;
        lock (_gate) {
            if (!completion.Task.IsCompleted) {
                overran = true;
                _stalled.Add(key);
                _capacity.Release();
            }
        }
        return null;
    }

    private bool IsRefused(string key) {
        lock (_gate) return _stalled.Count >= MaxStalledQueries || _stalled.Contains(key);
    }
}
