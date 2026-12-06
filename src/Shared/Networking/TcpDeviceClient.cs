using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using SmartRoomControl.Shared.Protocol;

namespace SmartRoomControl.Shared.Networking;

/// <summary>
/// Full-duplex line-delimited TCP client for a single AV device.
/// Serializes outgoing commands with a semaphore and isolates unsolicited EVT telemetry from command ACKs.
/// </summary>
public sealed class TcpDeviceClient : IAsyncDisposable
{
    private readonly string _host;
    private readonly int _port;
    private readonly int _reconnectDelayMs;
    private readonly SemaphoreSlim _commandLock = new(1, 1);
    private readonly object _stateLock = new();

    private CancellationTokenSource? _lifecycleCts;
    private Task? _connectionLoopTask;
    private TcpClient? _tcpClient;
    private StreamWriter? _writer;
    private TaskCompletionSource<AvFrame>? _pendingCommandTcs;
    private int _disposed;

    public TcpDeviceClient(string deviceCode, string host, int port, int reconnectDelayMs = 3000)
    {
        DeviceCode = deviceCode;
        _host = host;
        _port = port;
        _reconnectDelayMs = reconnectDelayMs;
    }

    public string DeviceCode { get; }
    public bool IsConnected { get; private set; }

    public event Action<string>? Connected;
    public event Action<string>? Disconnected;
    public event Action<string, AvFrame>? TelemetryReceived;
    public event Action<ProtocolLogEntry>? FrameLogged;

    public void Start()
    {
        if (_lifecycleCts is not null)
        {
            return;
        }

        _lifecycleCts = new CancellationTokenSource();
        _connectionLoopTask = Task.Run(() => RunConnectionLoopAsync(_lifecycleCts.Token));
    }

    public async Task<CommandResult> SendCommandAsync(
        string command,
        int timeoutMs = 2000,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) == 1, this);

        var trimmedCommand = command.Trim();
        await _commandLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        var stopwatch = Stopwatch.StartNew();

        try
        {
            StreamWriter? writer;
            TaskCompletionSource<AvFrame> tcs;

            lock (_stateLock)
            {
                if (!IsConnected || _writer is null)
                {
                    return new CommandResult(false, null, "Device is offline.", stopwatch.ElapsedMilliseconds, false);
                }

                tcs = new TaskCompletionSource<AvFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
                _pendingCommandTcs = tcs;
                writer = _writer;
            }

            try
            {
                await writer.WriteLineAsync(trimmedCommand.AsMemory(), cancellationToken).ConfigureAwait(false);
                await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                LogFrame("TX", trimmedCommand, null);
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
            {
                ClearPendingTcs(tcs);
                return new CommandResult(false, null, $"Socket write failed: {ex.Message}", stopwatch.ElapsedMilliseconds, false);
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeoutMs);

            try
            {
                var frame = await tcs.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
                stopwatch.Stop();
                LogFrame("RX", frame.RawLine, stopwatch.ElapsedMilliseconds);

                return frame.Kind == AvFrameKind.Ok
                    ? new CommandResult(true, frame, null, stopwatch.ElapsedMilliseconds, false)
                    : new CommandResult(false, frame, frame.ErrorReason ?? "Device returned ERR.", stopwatch.ElapsedMilliseconds, false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                stopwatch.Stop();
                ClearPendingTcs(tcs);
                return new CommandResult(false, null, $"Command timed out after {timeoutMs}ms.", stopwatch.ElapsedMilliseconds, true);
            }
            catch (OperationCanceledException)
            {
                stopwatch.Stop();
                ClearPendingTcs(tcs);
                throw;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                ClearPendingTcs(tcs);
                return new CommandResult(false, null, ex.Message, stopwatch.ElapsedMilliseconds, false);
            }
        }
        finally
        {
            _commandLock.Release();
        }
    }

    private async Task RunConnectionLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient? client = null;
            try
            {
                client = new TcpClient { NoDelay = true };
                await client.ConnectAsync(_host, _port, ct).ConfigureAwait(false);

                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true) { NewLine = "\n" };

                lock (_stateLock)
                {
                    _tcpClient = client;
                    _writer = writer;
                    IsConnected = true;
                }

                Connected?.Invoke(DeviceCode);

                while (!ct.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line is null)
                    {
                        break;
                    }

                    HandleIncomingLine(line);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                // Connection failed or dropped; handled in finally and retried after reconnectDelayMs.
            }
            finally
            {
                var wasConnected = false;
                TaskCompletionSource<AvFrame>? pending;

                lock (_stateLock)
                {
                    wasConnected = IsConnected;
                    IsConnected = false;
                    _writer = null;
                    _tcpClient = null;
                    pending = _pendingCommandTcs;
                    _pendingCommandTcs = null;
                }

                pending?.TrySetException(new IOException("Connection closed while waiting for ACK."));
                client?.Dispose();

                if (wasConnected)
                {
                    Disconnected?.Invoke(DeviceCode);
                }
            }

            if (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(_reconnectDelayMs, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private void HandleIncomingLine(string line)
    {
        var frame = AvProtocol.Parse(line);
        if (frame.Kind == AvFrameKind.Evt)
        {
            LogFrame("RX", frame.RawLine, null);
            TelemetryReceived?.Invoke(DeviceCode, frame);
            return;
        }

        if (frame.Kind is AvFrameKind.Ok or AvFrameKind.Err)
        {
            TaskCompletionSource<AvFrame>? pending;
            lock (_stateLock)
            {
                pending = _pendingCommandTcs;
                if (pending is not null)
                {
                    _pendingCommandTcs = null;
                }
            }

            if (pending is null || !pending.TrySetResult(frame))
            {
                LogFrame("RX", frame.RawLine, null);
            }
            return;
        }

        LogFrame("RX", frame.RawLine, null);
    }

    private void ClearPendingTcs(TaskCompletionSource<AvFrame> tcs)
    {
        lock (_stateLock)
        {
            if (ReferenceEquals(_pendingCommandTcs, tcs))
            {
                _pendingCommandTcs = null;
            }
        }
    }

    private void LogFrame(string direction, string payload, long? rttMs)
    {
        FrameLogged?.Invoke(new ProtocolLogEntry(DateTime.Now, DeviceCode, direction, payload, rttMs));
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        if (_lifecycleCts is not null)
        {
            await _lifecycleCts.CancelAsync().ConfigureAwait(false);
        }

        lock (_stateLock)
        {
            _tcpClient?.Dispose();
            _tcpClient = null;
            _writer = null;
            IsConnected = false;
        }

        if (_connectionLoopTask is not null)
        {
            try
            {
                await _connectionLoopTask.ConfigureAwait(false);
            }
            catch
            {
                // Ignore shutdown exceptions.
            }
        }

        _lifecycleCts?.Dispose();
        _commandLock.Dispose();
    }
}
