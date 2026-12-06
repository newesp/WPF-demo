using System.Collections.Concurrent;
using SmartRoomControl.Shared.Concurrency;
using SmartRoomControl.Shared.Dtos;
using SmartRoomControl.Shared.Networking;

namespace SmartRoomControl.Tests;

public sealed class ConcurrencyTests
{
    [Fact]
    public async Task ScenarioMacroExecutor_RunsDistinctDevicesInParallel_SlowDeviceDoesNotBlockFastDevices()
    {
        var steps = new List<MacroStepDto>
        {
            new(1, "proj", "PWR ON"),
            new(2, "wall", "PWR ON"),
            new(3, "matrix", "ROUTE IN1 OUT1"),
            new(4, "audio", "VOL 65")
        };

        var completionTicks = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        var report = await ScenarioMacroExecutor.ExecuteAsync(steps, async (step, ct) =>
        {
            if (step.DeviceCode == "proj")
            {
                await Task.Delay(300, ct);
                completionTicks[step.DeviceCode] = Environment.TickCount64;
                return false;
            }

            await Task.Delay(20, ct);
            completionTicks[step.DeviceCode] = Environment.TickCount64;
            return true;
        });

        Assert.False(report.AllSucceeded);
        Assert.Equal(["proj"], report.FailedDevices);
        Assert.Equal(4, report.TotalSteps);
        Assert.Equal(3, report.SucceededSteps);

        Assert.True(completionTicks["wall"] < completionTicks["proj"]);
        Assert.True(completionTicks["matrix"] < completionTicks["proj"]);
        Assert.True(completionTicks["audio"] < completionTicks["proj"]);
    }

    [Fact]
    public async Task ScenarioMacroExecutor_PreservesStrictOrderWithinSameDevice()
    {
        var steps = new List<MacroStepDto>
        {
            new(1, "audio", "VOL 50"),
            new(2, "audio", "MUTE OFF"),
            new(3, "audio", "VOL 65")
        };

        var events = new ConcurrentQueue<string>();
        var activeCount = 0;
        var maxObservedActive = 0;

        var report = await ScenarioMacroExecutor.ExecuteAsync(steps, async (step, ct) =>
        {
            var current = Interlocked.Increment(ref activeCount);
            maxObservedActive = Math.Max(maxObservedActive, current);
            events.Enqueue($"START:{step.Order}:{step.Command}");
            await Task.Delay(step.Order == 1 ? 40 : 15, ct);
            events.Enqueue($"END:{step.Order}:{step.Command}");
            Interlocked.Decrement(ref activeCount);
            return true;
        });

        Assert.True(report.AllSucceeded);
        Assert.Equal(1, maxObservedActive);
        Assert.Equal(
            [
                "START:1:VOL 50",
                "END:1:VOL 50",
                "START:2:MUTE OFF",
                "END:2:MUTE OFF",
                "START:3:VOL 65",
                "END:3:VOL 65"
            ],
            events.ToArray());
    }

    [Fact]
    public async Task ProtocolLogPipeline_BatchesConcurrentProducerWritesIntoFewerFlushes()
    {
        var flushedEntries = new ConcurrentQueue<ProtocolLogEntry>();
        var flushCount = 0;

        await using (var pipeline = new ProtocolLogPipeline(
            batch =>
            {
                Interlocked.Increment(ref flushCount);
                foreach (var entry in batch)
                {
                    flushedEntries.Enqueue(entry);
                }
                return Task.CompletedTask;
            },
            capacity: 500,
            maxBatchSize: 50,
            flushIntervalMs: 40))
        {
            var producers = Enumerable.Range(0, 4).Select(workerId => Task.Run(() =>
            {
                for (var i = 0; i < 10; i++)
                {
                    pipeline.Enqueue(new ProtocolLogEntry(DateTime.Now, $"dev{workerId}", "TX", $"CMD {i}", null));
                }
            }));

            await Task.WhenAll(producers);
            await Task.Delay(150);
        }

        Assert.Equal(40, flushedEntries.Count);
        Assert.InRange(flushCount, 1, 10);
    }
}
