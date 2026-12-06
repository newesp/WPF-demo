using SmartRoomControl.DeviceSimulator.Devices;
using SmartRoomControl.DeviceSimulator.Hosting;
using SmartRoomControl.Shared.Models;
using SmartRoomControl.Shared.Networking;
using SmartRoomControl.Shared.Protocol;

namespace SmartRoomControl.Tests;

public sealed class TcpDeviceClientTests
{
    [Fact]
    public async Task SendCommandAsync_ReceivesOkAckAndMeasuresRtt()
    {
        var device = new DisplaySimulatedDevice("proj", "Projector", DeviceType.Projector, 42);
        await using var host = new SimulatedDeviceHost(device, port: 0, telemetryInterval: TimeSpan.FromMinutes(1));
        await host.StartAsync();

        await using var client = new TcpDeviceClient("proj", "127.0.0.1", host.ListeningPort, reconnectDelayMs: 100);
        var connectedTcs = new TaskCompletionSource();
        client.Connected += _ => connectedTcs.TrySetResult();
        client.Start();
        await connectedTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));

        var result = await client.SendCommandAsync("PWR ON", timeoutMs: 2000);

        Assert.True(result.IsSuccess);
        Assert.False(result.IsTimeout);
        Assert.NotNull(result.Frame);
        Assert.Equal("ON", result.Frame!.GetField("PWR"));
        Assert.True(result.ElapsedMs >= 0);
    }

    [Fact]
    public async Task SendCommandAsync_UnsolicitedEvtDuringDelayedAck_DoesNotFalselyResolveCommand()
    {
        var device = new DisplaySimulatedDevice("proj", "Projector", DeviceType.Projector, 42);
        await using var host = new SimulatedDeviceHost(device, port: 0, telemetryInterval: TimeSpan.FromMinutes(1));
        host.DelayMs = 250;
        await host.StartAsync();

        await using var client = new TcpDeviceClient("proj", "127.0.0.1", host.ListeningPort, reconnectDelayMs: 100);
        var connectedTcs = new TaskCompletionSource();
        var evtTcs = new TaskCompletionSource<AvFrame>();
        client.Connected += _ => connectedTcs.TrySetResult();
        client.TelemetryReceived += (_, frame) => evtTcs.TrySetResult(frame);
        client.Start();
        await connectedTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));

        var commandTask = client.SendCommandAsync("PWR ON", timeoutMs: 2000);
        await Task.Delay(50);
        device.SetTemperature(80);
        await host.PushTelemetryAsync("EVT TEMP=80C OVERHEAT");

        var evtFrame = await evtTcs.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var commandResult = await commandTask;

        Assert.Equal(AvFrameKind.Evt, evtFrame.Kind);
        Assert.True(evtFrame.HasFlag("OVERHEAT"));
        Assert.True(commandResult.IsSuccess);
        Assert.Equal(AvFrameKind.Ok, commandResult.Frame!.Kind);
        Assert.Equal("ON", commandResult.Frame.GetField("PWR"));
    }

    [Fact]
    public async Task SendCommandAsync_WhenDeviceDelayExceedsTimeout_ReturnsTimeoutFailure()
    {
        var device = new AudioDspDevice();
        await using var host = new SimulatedDeviceHost(device, port: 0, telemetryInterval: TimeSpan.FromMinutes(1));
        host.DelayMs = 600;
        await host.StartAsync();

        await using var client = new TcpDeviceClient("audio", "127.0.0.1", host.ListeningPort, reconnectDelayMs: 100);
        var connectedTcs = new TaskCompletionSource();
        client.Connected += _ => connectedTcs.TrySetResult();
        client.Start();
        await connectedTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));

        var result = await client.SendCommandAsync("VOL 80", timeoutMs: 150);

        Assert.False(result.IsSuccess);
        Assert.True(result.IsTimeout);
    }

    [Fact]
    public async Task SendCommandAsync_WhenDeviceReturnsErr_ReturnsFailureWithoutTimeout()
    {
        var device = new MatrixSwitcherDevice();
        await using var host = new SimulatedDeviceHost(device, port: 0, telemetryInterval: TimeSpan.FromMinutes(1));
        host.ForceNextError = true;
        await host.StartAsync();

        await using var client = new TcpDeviceClient("matrix", "127.0.0.1", host.ListeningPort, reconnectDelayMs: 100);
        var connectedTcs = new TaskCompletionSource();
        client.Connected += _ => connectedTcs.TrySetResult();
        client.Start();
        await connectedTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));

        var result = await client.SendCommandAsync("ROUTE IN2 OUT1", timeoutMs: 2000);

        Assert.False(result.IsSuccess);
        Assert.False(result.IsTimeout);
        Assert.Equal("BUSY", result.ErrorMessage);
    }

    [Fact]
    public async Task Client_AutomaticallyReconnectsAfterDeviceDropAndRestart()
    {
        var device = new DisplaySimulatedDevice("wall", "VideoWall", DeviceType.VideoWall, 38);
        await using var host = new SimulatedDeviceHost(device, port: 0, telemetryInterval: TimeSpan.FromMinutes(1));
        await host.StartAsync();
        var port = host.ListeningPort;

        await using var client = new TcpDeviceClient("wall", "127.0.0.1", port, reconnectDelayMs: 150);
        var firstConnect = new TaskCompletionSource();
        var disconnected = new TaskCompletionSource();
        var secondConnect = new TaskCompletionSource();
        var connectCount = 0;

        client.Connected += _ =>
        {
            if (Interlocked.Increment(ref connectCount) == 1)
            {
                firstConnect.TrySetResult();
            }
            else
            {
                secondConnect.TrySetResult();
            }
        };
        client.Disconnected += _ => disconnected.TrySetResult();

        client.Start();
        await firstConnect.Task.WaitAsync(TimeSpan.FromSeconds(3));

        await host.DropAsync();
        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(client.IsConnected);

        // Rebind on same port.
        await using var restartedHost = new SimulatedDeviceHost(device, port: port, telemetryInterval: TimeSpan.FromMinutes(1));
        await restartedHost.StartAsync();
        await secondConnect.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(client.IsConnected);

        var res = await client.SendCommandAsync("STATUS?", timeoutMs: 2000);
        Assert.True(res.IsSuccess);
    }
}
