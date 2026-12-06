using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartRoomControl.Shared.Models;
using SmartRoomControl.Shared.Networking;
using SmartRoomControl.Shared.Protocol;

namespace SmartRoomControl.Wpf.ViewModels;

public sealed partial class DisplayDeviceViewModel : ObservableObject
{
    private readonly Action<string, string> _notifyAlert;
    private readonly Action<string, string> _notifyInfo;
    private readonly Action<string> _clearAlertForSource;
    private TcpDeviceClient? _client;

    public DisplayDeviceViewModel(
        string code,
        string displayName,
        Action<string, string> notifyAlert,
        Action<string, string> notifyInfo,
        Action<string> clearAlertForSource)
    {
        Code = code;
        DisplayName = displayName;
        _notifyAlert = notifyAlert;
        _notifyInfo = notifyInfo;
        _clearAlertForSource = clearAlertForSource;
    }

    public string Code { get; }
    public string DisplayName { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsControllable))]
    [NotifyPropertyChangedFor(nameof(PowerButtonLabel))]
    private DeviceConnectionState _connectionState = DeviceConnectionState.Offline;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PowerButtonLabel))]
    [NotifyPropertyChangedFor(nameof(PowerStatusText))]
    private bool _isPowerOn;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverheat))]
    [NotifyPropertyChangedFor(nameof(TemperatureDisplay))]
    private int _temperatureC;

    [ObservableProperty]
    private string? _lastError;

    public bool IsOverheat => TemperatureC >= AvProtocol.OverheatThresholdC;
    public string TemperatureDisplay => TemperatureC > 0 ? $"{TemperatureC}°C" : "--°C";
    public bool IsControllable => ConnectionState is DeviceConnectionState.Synced or DeviceConnectionState.Error;
    public string PowerStatusText => IsPowerOn ? "POWER ON" : "STANDBY";

    public string PowerButtonLabel => ConnectionState switch
    {
        DeviceConnectionState.Offline => "設備離線",
        DeviceConnectionState.Hydrating => "同步狀態中...",
        DeviceConnectionState.Pending => "等待 ACK 回應...",
        _ => IsPowerOn ? "關閉電源 (PWR OFF)" : "開啟電源 (PWR ON)"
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
        var pwr = frame.GetField("PWR");
        if (string.Equals(pwr, "ON", StringComparison.OrdinalIgnoreCase))
        {
            IsPowerOn = true;
        }
        else if (string.Equals(pwr, "OFF", StringComparison.OrdinalIgnoreCase))
        {
            IsPowerOn = false;
        }

        if (AvProtocol.TryParseTemperature(frame, out var temp))
        {
            UpdateTemperature(temp);
        }

        ConnectionState = DeviceConnectionState.Synced;
        LastError = null;
        _clearAlertForSource(Code);
    }

    public void ApplyTelemetry(AvFrame frame)
    {
        if (AvProtocol.TryParseTemperature(frame, out var temp))
        {
            UpdateTemperature(temp);
        }
    }

    private void UpdateTemperature(int temp)
    {
        var wasOverheat = IsOverheat;
        TemperatureC = temp;
        if (!wasOverheat && IsOverheat)
        {
            _notifyAlert($"{Code}:temp", $"警示：{DisplayName} 溫度過高 ({TemperatureC}°C)！");
        }
        else if (wasOverheat && !IsOverheat)
        {
            _notifyInfo($"{Code}:temp", $"{DisplayName} 溫度已恢復正常 ({TemperatureC}°C)。");
        }
    }

    [RelayCommand]
    private async Task TogglePowerAsync()
    {
        if (_client is null || !IsControllable)
        {
            return;
        }

        var targetOn = !IsPowerOn;
        var cmd = targetOn ? "PWR ON" : "PWR OFF";
        await ExecuteCommandAsync(cmd);
    }

    public async Task<bool> ExecuteCommandAsync(string command)
    {
        if (_client is null || ConnectionState == DeviceConnectionState.Offline)
        {
            LastError = "設備離線，無法執行指令";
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

        // Revert to Synced if still connected, otherwise Offline handles itself.
        ConnectionState = _client.IsConnected ? DeviceConnectionState.Synced : DeviceConnectionState.Offline;
        var reason = result.IsTimeout
            ? "指令逾時 (2000ms 未收到 ACK)"
            : $"設備拒絕指令 (ERR {result.ErrorMessage ?? "UNKNOWN"})";
        LastError = reason;
        _notifyAlert(Code, $"{DisplayName}: {reason}");
        return false;
    }
}
