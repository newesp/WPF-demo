using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartRoomControl.Shared.Models;
using SmartRoomControl.Shared.Networking;
using SmartRoomControl.Shared.Protocol;

namespace SmartRoomControl.Wpf.ViewModels;

public sealed partial class MatrixViewModel : ObservableObject
{
    private readonly Action<string, string> _notifyAlert;
    private readonly Action<string> _clearAlertForSource;
    private TcpDeviceClient? _client;

    public MatrixViewModel(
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
    private DeviceConnectionState _connectionState = DeviceConnectionState.Offline;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Out1DisplayName))]
    [NotifyPropertyChangedFor(nameof(IsIn1Out1))]
    [NotifyPropertyChangedFor(nameof(IsIn2Out1))]
    [NotifyPropertyChangedFor(nameof(IsIn3Out1))]
    private string _out1Source = "IN1";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Out2DisplayName))]
    [NotifyPropertyChangedFor(nameof(IsIn1Out2))]
    [NotifyPropertyChangedFor(nameof(IsIn2Out2))]
    [NotifyPropertyChangedFor(nameof(IsIn3Out2))]
    private string _out2Source = "IN3";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPendingIn1Out1))]
    [NotifyPropertyChangedFor(nameof(IsPendingIn2Out1))]
    [NotifyPropertyChangedFor(nameof(IsPendingIn3Out1))]
    [NotifyPropertyChangedFor(nameof(IsPendingIn1Out2))]
    [NotifyPropertyChangedFor(nameof(IsPendingIn2Out2))]
    [NotifyPropertyChangedFor(nameof(IsPendingIn3Out2))]
    private string? _pendingCellKey;

    [ObservableProperty]
    private string? _lastError;

    public bool IsControllable => ConnectionState is DeviceConnectionState.Synced or DeviceConnectionState.Error;

    public bool IsIn1Out1 => Out1Source == "IN1";
    public bool IsIn2Out1 => Out1Source == "IN2";
    public bool IsIn3Out1 => Out1Source == "IN3";
    public bool IsIn1Out2 => Out2Source == "IN1";
    public bool IsIn2Out2 => Out2Source == "IN2";
    public bool IsIn3Out2 => Out2Source == "IN3";

    public bool IsPendingIn1Out1 => PendingCellKey == "IN1_OUT1";
    public bool IsPendingIn2Out1 => PendingCellKey == "IN2_OUT1";
    public bool IsPendingIn3Out1 => PendingCellKey == "IN3_OUT1";
    public bool IsPendingIn1Out2 => PendingCellKey == "IN1_OUT2";
    public bool IsPendingIn2Out2 => PendingCellKey == "IN2_OUT2";
    public bool IsPendingIn3Out2 => PendingCellKey == "IN3_OUT2";

    public string Out1DisplayName => FormatInputLabel(Out1Source);
    public string Out2DisplayName => FormatInputLabel(Out2Source);

    public void AttachClient(TcpDeviceClient client) => _client = client;

    public void MarkOffline()
    {
        ConnectionState = DeviceConnectionState.Offline;
        PendingCellKey = null;
        LastError = "TCP 連線中斷，每 3 秒自動重連中...";
    }

    public void MarkHydrating()
    {
        ConnectionState = DeviceConnectionState.Hydrating;
        PendingCellKey = null;
        LastError = null;
    }

    public void ApplyAckFrame(AvFrame frame)
    {
        var out1 = frame.GetField("OUT1");
        if (!string.IsNullOrWhiteSpace(out1))
        {
            Out1Source = out1.ToUpperInvariant();
        }

        var out2 = frame.GetField("OUT2");
        if (!string.IsNullOrWhiteSpace(out2))
        {
            Out2Source = out2.ToUpperInvariant();
        }

        PendingCellKey = null;
        ConnectionState = DeviceConnectionState.Synced;
        LastError = null;
        _clearAlertForSource(Code);
    }

    [RelayCommand]
    private async Task SelectRouteAsync(string routeSpec)
    {
        if (!IsControllable || string.IsNullOrWhiteSpace(routeSpec))
        {
            return;
        }

        var parts = routeSpec.Split('_');
        if (parts.Length != 2)
        {
            return;
        }

        var cmd = $"ROUTE {parts[0]} {parts[1]}";
        await ExecuteCommandAsync(cmd, routeSpec);
    }

    public async Task<bool> ExecuteCommandAsync(string command, string? cellKey = null)
    {
        if (_client is null || ConnectionState == DeviceConnectionState.Offline)
        {
            LastError = "矩陣設備離線";
            return false;
        }

        if (cellKey is null)
        {
            var tokens = command.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 3 && tokens[0].Equals("ROUTE", StringComparison.OrdinalIgnoreCase))
            {
                cellKey = $"{tokens[1].ToUpperInvariant()}_{tokens[2].ToUpperInvariant()}";
            }
        }

        PendingCellKey = cellKey;
        ConnectionState = DeviceConnectionState.Pending;
        LastError = null;

        var result = await _client.SendCommandAsync(command);
        PendingCellKey = null;

        if (result.IsSuccess && result.Frame is not null)
        {
            ApplyAckFrame(result.Frame);
            return true;
        }

        ConnectionState = _client.IsConnected ? DeviceConnectionState.Synced : DeviceConnectionState.Offline;
        var reason = result.IsTimeout
            ? "矩陣切換逾時 (2000ms 未收到 ACK)"
            : $"設備拒絕指令 (ERR {result.ErrorMessage ?? "UNKNOWN"})";
        LastError = reason;
        _notifyAlert(Code, $"{DisplayName}: {reason}");
        return false;
    }

    private static string FormatInputLabel(string input) => input switch
    {
        "IN1" => "筆電 1 (HDMI1)",
        "IN2" => "筆電 2 (HDMI2)",
        "IN3" => "攝影機 (CAM1)",
        _ => input
    };
}
