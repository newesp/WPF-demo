using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartRoomControl.Shared.Models;
using SmartRoomControl.Shared.Networking;
using SmartRoomControl.Shared.Protocol;

namespace SmartRoomControl.Wpf.ViewModels;

public sealed partial class AudioDspViewModel : ObservableObject, IDisposable
{
    private readonly Action<string, string> _notifyAlert;
    private readonly Action<string> _clearAlertForSource;
    private TcpDeviceClient? _client;
    private bool _suppressSliderSideEffect;
    private bool _isDragging;
    private DateTime _lastThrottleSentUtc = DateTime.MinValue;
    private int _queuedVolume = -1;
    private CancellationTokenSource? _throttleCts;

    public AudioDspViewModel(
        string code,
        string displayName,
        Action<string, string> notifyAlert,
        Action<string> clearAlertForSource)
    {
        Code = code;
        DisplayName = displayName;
        _notifyAlert = notifyAlert;
        _clearAlertForSource = clearAlertForSource;
    }

    public string Code { get; }
    public string DisplayName { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsControllable))]
    [NotifyPropertyChangedFor(nameof(MuteButtonText))]
    private DeviceConnectionState _connectionState = DeviceConnectionState.Offline;

    [ObservableProperty]
    private int _sliderValue = 50;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmedVolumeText))]
    private int _confirmedVolume = 50;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuteButtonText))]
    private bool _isMuted;

    [ObservableProperty]
    private string? _lastError;

    public bool IsControllable => ConnectionState is not DeviceConnectionState.Offline and not DeviceConnectionState.Hydrating;
    public string ConfirmedVolumeText => $"已確認音量: {ConfirmedVolume}%";

    public string MuteButtonText => ConnectionState switch
    {
        DeviceConnectionState.Offline => "設備離線",
        DeviceConnectionState.Hydrating => "同步中...",
        _ => IsMuted ? "已靜音 (MIC MUTED) — 點擊解除" : "麥克風開啟中 — 點擊靜音"
    };

    public void AttachClient(TcpDeviceClient client) => _client = client;

    public void MarkOffline()
    {
        ConnectionState = DeviceConnectionState.Offline;
        LastError = "TCP 連線中斷，每 3 秒自動重連中...";
    }

    public void MarkHydrating()
    {
        ConnectionState = DeviceConnectionState.Hydrating;
        LastError = null;
    }

    public void ApplyAckFrame(AvFrame frame)
    {
        var volText = frame.GetField("VOL");
        if (int.TryParse(volText, out var vol))
        {
            ConfirmedVolume = vol;
            if (!_isDragging)
            {
                SetSliderWithoutSend(vol);
            }
        }

        var muteText = frame.GetField("MUTE");
        if (string.Equals(muteText, "ON", StringComparison.OrdinalIgnoreCase))
        {
            IsMuted = true;
        }
        else if (string.Equals(muteText, "OFF", StringComparison.OrdinalIgnoreCase))
        {
            IsMuted = false;
        }

        ConnectionState = DeviceConnectionState.Synced;
        LastError = null;
        _clearAlertForSource(Code);
    }

    partial void OnSliderValueChanged(int value)
    {
        if (_suppressSliderSideEffect || _client is null || ConnectionState == DeviceConnectionState.Offline)
        {
            return;
        }

        if (!_isDragging)
        {
            // Programmatic or single-click jump on track.
            _ = SendVolumeWithThrottleAsync(value, forceImmediate: true);
            return;
        }

        _ = SendVolumeWithThrottleAsync(value, forceImmediate: false);
    }

    public void BeginDrag()
    {
        _isDragging = true;
        _lastThrottleSentUtc = DateTime.UtcNow;
    }

    public async Task EndDragAsync()
    {
        _isDragging = false;
        ReplaceThrottleCts(null);
        await SendVolumeCommandAsync(SliderValue, snapOnFailure: true);
    }

    private async Task SendVolumeWithThrottleAsync(int targetVolume, bool forceImmediate)
    {
        _queuedVolume = targetVolume;
        var elapsed = (DateTime.UtcNow - _lastThrottleSentUtc).TotalMilliseconds;

        if (forceImmediate || elapsed >= 150)
        {
            _lastThrottleSentUtc = DateTime.UtcNow;
            await SendVolumeCommandAsync(targetVolume, snapOnFailure: !forceImmediate ? false : true);
            return;
        }

        var cts = new CancellationTokenSource();
        ReplaceThrottleCts(cts);
        var delayMs = Math.Max(10, 150 - (int)elapsed);

        try
        {
            await Task.Delay(delayMs, cts.Token);
            if (!cts.IsCancellationRequested && _isDragging)
            {
                _lastThrottleSentUtc = DateTime.UtcNow;
                await SendVolumeCommandAsync(_queuedVolume, snapOnFailure: false);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer slider change or drag completion.
        }
    }

    private void ReplaceThrottleCts(CancellationTokenSource? next)
    {
        var previous = _throttleCts;
        _throttleCts = next;
        if (previous is not null)
        {
            try { previous.Cancel(); } catch { }
            previous.Dispose();
        }
    }

    public void Dispose()
    {
        ReplaceThrottleCts(null);
    }

    private async Task<bool> SendVolumeCommandAsync(int targetVolume, bool snapOnFailure)
    {
        if (_client is null || ConnectionState == DeviceConnectionState.Offline)
        {
            if (snapOnFailure)
            {
                SetSliderWithoutSend(ConfirmedVolume);
            }
            return false;
        }

        ConnectionState = DeviceConnectionState.Pending;
        LastError = null;

        var result = await _client.SendCommandAsync($"VOL {targetVolume}");
        if (result.IsSuccess && result.Frame is not null)
        {
            ApplyAckFrame(result.Frame);
            return true;
        }

        ConnectionState = _client.IsConnected ? DeviceConnectionState.Synced : DeviceConnectionState.Offline;
        if (snapOnFailure)
        {
            SetSliderWithoutSend(ConfirmedVolume);
        }

        var reason = result.IsTimeout
            ? "音量調整逾時 (2000ms 未收到 ACK)"
            : $"設備拒絕指令 (ERR {result.ErrorMessage ?? "UNKNOWN"})";
        LastError = reason;
        _notifyAlert(Code, $"{DisplayName}: {reason}");
        return false;
    }

    [RelayCommand]
    private async Task ToggleMuteAsync()
    {
        if (_client is null || ConnectionState is DeviceConnectionState.Offline or DeviceConnectionState.Hydrating or DeviceConnectionState.Pending)
        {
            return;
        }

        var targetMute = !IsMuted;
        await ExecuteCommandAsync(targetMute ? "MUTE ON" : "MUTE OFF");
    }

    public async Task<bool> ExecuteCommandAsync(string command)
    {
        if (_client is null || ConnectionState == DeviceConnectionState.Offline)
        {
            LastError = "音訊處理器離線";
            return false;
        }

        ConnectionState = DeviceConnectionState.Pending;
        LastError = null;

        var result = await _client.SendCommandAsync(command);
        if (result.IsSuccess && result.Frame is not null)
        {
            ApplyAckFrame(result.Frame);
            return true;
        }

        ConnectionState = _client.IsConnected ? DeviceConnectionState.Synced : DeviceConnectionState.Offline;
        SetSliderWithoutSend(ConfirmedVolume);

        var reason = result.IsTimeout
            ? "音訊指令逾時 (2000ms 未收到 ACK)"
            : $"設備拒絕指令 (ERR {result.ErrorMessage ?? "UNKNOWN"})";
        LastError = reason;
        _notifyAlert(Code, $"{DisplayName}: {reason}");
        return false;
    }

    private void SetSliderWithoutSend(int value)
    {
        _suppressSliderSideEffect = true;
        try
        {
            SliderValue = value;
        }
        finally
        {
            _suppressSliderSideEffect = false;
        }
    }
}
