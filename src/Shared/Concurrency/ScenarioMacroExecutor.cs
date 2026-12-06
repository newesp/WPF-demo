using System.Collections.Concurrent;
using System.Diagnostics;
using SmartRoomControl.Shared.Dtos;

namespace SmartRoomControl.Shared.Concurrency;

public sealed record MacroExecutionReport(
    bool AllSucceeded,
    IReadOnlyList<string> FailedDevices,
    int TotalSteps,
    int SucceededSteps,
    long ElapsedMs);

/// <summary>
/// Executes scenario macro steps concurrently across distinct devices while preserving strict step ordering per device.
/// Prevents a slow or timed-out device from blocking healthy devices in the same room.
/// </summary>
public static class ScenarioMacroExecutor
{
    public static async Task<MacroExecutionReport> ExecuteAsync(
        IReadOnlyList<MacroStepDto> steps,
        Func<MacroStepDto, CancellationToken, Task<bool>> dispatchStepAsync,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        if (steps.Count == 0)
        {
            stopwatch.Stop();
            return new MacroExecutionReport(true, [], 0, 0, stopwatch.ElapsedMilliseconds);
        }

        var failedDevices = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        var succeededSteps = 0;

        var deviceGroups = steps
            .OrderBy(s => s.Order)
            .GroupBy(s => s.DeviceCode, StringComparer.OrdinalIgnoreCase);

        var tasks = deviceGroups.Select(group => Task.Run(async () =>
        {
            foreach (var step in group)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var ok = await dispatchStepAsync(step, cancellationToken).ConfigureAwait(false);
                if (ok)
                {
                    Interlocked.Increment(ref succeededSteps);
                }
                else
                {
                    failedDevices.TryAdd(step.DeviceCode, 0);
                }
            }
        }, cancellationToken));

        await Task.WhenAll(tasks).ConfigureAwait(false);
        stopwatch.Stop();

        var failedList = failedDevices.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        return new MacroExecutionReport(
            failedList.Count == 0,
            failedList,
            steps.Count,
            succeededSteps,
            stopwatch.ElapsedMilliseconds);
    }
}
