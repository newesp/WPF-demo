using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SmartRoomControl.DeviceSimulator.Devices;

namespace SmartRoomControl.DeviceSimulator.Hosting;

/// <summary>
/// Hosts a single simulated AV device over a dedicated TCP listener with runtime fault injection.
/// </summary>
public sealed class SimulatedDeviceHost : IAsyncDisposable
{
    private readonly int _configuredPort;
    private readonly TimeSpan _telemetryInterval;
    private readonly ConcurrentDictionary<Guid, ClientSession> _sessions = new();
    private readonly object _lifecycleLock = new();

    private TcpListener? _listener;
    private CancellationTokenSource? _hostCts;
    private Task? _acceptLoopTask;
    private Task? _telemetryLoopTask;
    private int _delayMs;
    private bool _forceNextError;

    public SimulatedDeviceHost(ISimulatedDevice device, int port, TimeSpan? telemetryInterval = null)
    {
        Device = device;
        _configuredPort = port;
        _telemetryInterval = telemetryInterval ?? TimeSpan.FromSeconds(5);
    }

    public ISimulatedDevice Device { get; }
    public int ListeningPort { get; private set; }
    public bool IsListening { get; private set; }

    public int DelayMs
    {
        get => Volatile.Read(ref _delayMs);
        set => Volatile.Write(ref _delayMs, Math.Max(0, value));
    }

    public bool ForceNextError
    {
        get => Volatile.Read(ref _forceNextError);
        set => Volatile.Write(ref _forceNextError, value);
    }

    public int ConnectedClientCount => _sessions.Count;

    public event Action<string>? LogMessage;

    public Task StartAsync()
    {
        lock (_lifecycleLock)
        {
            if (IsListening)
            {
                return Task.CompletedTask;
            }

            _hostCts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Loopback, _configuredPort);
            _listener.Start();
            ListeningPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
            IsListening = true;

            _acceptLoopTask = Task.Run(() => AcceptLoopAsync(_listener, _hostCts.Token));
            if (Device.SupportsTelemetry)
            {
                _telemetryLoopTask = Task.Run(() => TelemetryLoopAsync(_hostCts.Token));
            }
        }

        Log($"Listening on 127.0.0.1:{ListeningPort}");
        return Task.CompletedTask;
    }

    public async Task DropAsync()
    {
        CancellationTokenSource? cts;
        TcpListener? listener;
        Task? acceptTask;
        Task? telemetryTask;

        lock (_lifecycleLock)
        {
            if (!IsListening)
            {
                return;
            }

            IsListening = false;
            cts = _hostCts;
            listener = _listener;
            acceptTask = _acceptLoopTask;
            telemetryTask = _telemetryLoopTask;
            _hostCts = null;
            _listener = null;
            _acceptLoopTask = null;
            _telemetryLoopTask = null;
        }

        if (cts is not null)
        {
            await cts.CancelAsync().ConfigureAwait(false);
        }

        listener?.Stop();

        foreach (var entry in _sessions)
        {
            entry.Value.Dispose();
        }
        _sessions.Clear();

        if (acceptTask is not null)
        {
            try { await acceptTask.ConfigureAwait(false); } catch { }
        }

        if (telemetryTask is not null)
        {
            try { await telemetryTask.ConfigureAwait(false); } catch { }
        }

        cts?.Dispose();
        Log("Listener dropped (simulated offline).");
    }

    public async Task PushTelemetryAsync(string evtLine)
    {
        foreach (var session in _sessions.Values)
        {
            await session.SendLineAsync(evtLine).ConfigureAwait(false);
        }

        if (!_sessions.IsEmpty)
        {
            Log($"TX EVT -> {evtLine}");
        }
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                client.NoDelay = true;
                var sessionId = Guid.NewGuid();
                var session = new ClientSession(client);
                _sessions[sessionId] = session;
                Log($"Client connected (active={_sessions.Count})");
                _ = Task.Run(() => HandleClientAsync(sessionId, session, ct), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException) when (ct.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task HandleClientAsync(Guid sessionId, ClientSession session, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var line = await session.Reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (line is null)
                {
                    break;
                }

                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    continue;
                }

                Log($"RX <- {trimmed}");

                var delay = DelayMs;
                if (delay > 0)
                {
                    await Task.Delay(delay, ct).ConfigureAwait(false);
                }

                string response;
                if (InterlockedExchangeForceError())
                {
                    response = "ERR BUSY";
                }
                else
                {
                    response = Device.ProcessCommand(trimmed);
                }

                await session.SendLineAsync(response, ct).ConfigureAwait(false);
                Log($"TX -> {response}");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
        }
        finally
        {
            _sessions.TryRemove(sessionId, out _);
            session.Dispose();
            Log($"Client disconnected (active={_sessions.Count})");
        }
    }

    private bool InterlockedExchangeForceError()
    {
        if (!Volatile.Read(ref _forceNextError))
        {
            return false;
        }

        Volatile.Write(ref _forceNextError, false);
        return true;
    }

    private async Task TelemetryLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_telemetryInterval, ct).ConfigureAwait(false);
                if (_sessions.IsEmpty)
                {
                    continue;
                }

                var evt = Device.BuildTelemetryEvent();
                if (!string.IsNullOrWhiteSpace(evt))
                {
                    await PushTelemetryAsync(evt).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private void Log(string message)
    {
        LogMessage?.Invoke($"[{DateTime.Now:HH:mm:ss}] [{Device.Code}] {message}");
    }

    public async ValueTask DisposeAsync()
    {
        await DropAsync().ConfigureAwait(false);
    }

    private sealed class ClientSession : IDisposable
    {
        private readonly TcpClient _client;
        private readonly NetworkStream _stream;
        private readonly StreamWriter _writer;
        private readonly SemaphoreSlim _writeLock = new(1, 1);

        public ClientSession(TcpClient client)
        {
            _client = client;
            _stream = client.GetStream();
            Reader = new StreamReader(_stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            _writer = new StreamWriter(_stream, new UTF8Encoding(false), leaveOpen: true) { NewLine = "\n" };
        }

        public StreamReader Reader { get; }

        public async Task SendLineAsync(string line, CancellationToken ct = default)
        {
            await _writeLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                await _writer.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
                await _writer.FlushAsync(ct).ConfigureAwait(false);
            }
            finally
            {
                _writeLock.Release();
            }
        }

        public void Dispose()
        {
            Reader.Dispose();
            _writer.Dispose();
            _stream.Dispose();
            _client.Dispose();
            _writeLock.Dispose();
        }
    }
}
