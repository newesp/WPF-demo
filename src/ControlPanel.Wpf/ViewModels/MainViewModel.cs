using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartRoomControl.Shared.Concurrency;
using SmartRoomControl.Shared.Dtos;
using SmartRoomControl.Shared.Models;
using SmartRoomControl.Shared.Networking;
using SmartRoomControl.Shared.Protocol;
using SmartRoomControl.Wpf.Services;

namespace SmartRoomControl.Wpf.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IAsyncDisposable
{
    private const int MaxLogEntries = 300;
    private readonly RoomApiClient _apiClient = new();
    private readonly Dictionary<string, TcpDeviceClient> _clients = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _disconnectedDevices = new(StringComparer.OrdinalIgnoreCase);
    private readonly ProtocolLogPipeline _logPipeline;
    private string _roomId = "default";
    private string? _alertSourceKey;
    private CancellationTokenSource? _infoAutoHideCts;

    public MainViewModel()
    {
        Projector = new DisplayDeviceViewModel("proj", "主投影機 (Extron)", ShowAlert, ShowInfo, ClearAlertForSource);
        VideoWall = new DisplayDeviceViewModel("wall", "LED 電視牆", ShowAlert, ShowInfo, ClearAlertForSource);
        Matrix = new MatrixViewModel("matrix", "訊號矩陣 (Extron DXP)", ShowAlert, ClearAlertForSource);
        Audio = new AudioDspViewModel("audio", "音訊處理器 (Biamp Tesira)", ShowAlert, ClearAlertForSource);
        _logPipeline = new ProtocolLogPipeline(FlushLogBatchAsync, capacity: 500, maxBatchSize: 50, flushIntervalMs: 50);
    }

    public DisplayDeviceViewModel Projector { get; }
    public DisplayDeviceViewModel VideoWall { get; }
    public MatrixViewModel Matrix { get; }
    public AudioDspViewModel Audio { get; }

    public ObservableCollection<ScenarioItemViewModel> Scenarios { get; } = [];
    public ObservableCollection<ProtocolLogEntry> ProtocolLogs { get; } = [];

    [ObservableProperty]
    private string _roomName = "戰情室連線中...";

    [ObservableProperty]
    private bool _isApiConnected;

    [ObservableProperty]
    private bool _isApiOffline;

    [ObservableProperty]
    private string _apiErrorMessage = string.Empty;

    [ObservableProperty]
    private string _alertMessage = string.Empty;

    [ObservableProperty]
    private bool _isAlertError;

    [ObservableProperty]
    private bool _isSaveDialogOpen;

    [ObservableProperty]
    private string _newScenarioName = string.Empty;

    [ObservableProperty]
    private string _saveValidationError = string.Empty;

    [ObservableProperty]
    private bool _isExecutingScenario;

    public async Task InitializeAsync()
    {
        await LoadRoomProfileAsync();
    }

    [RelayCommand]
    private async Task RetryConnectAsync()
    {
        await LoadRoomProfileAsync();
    }

    private async Task LoadRoomProfileAsync()
    {
        IsApiOffline = false;
        ApiErrorMessage = string.Empty;

        try
        {
            var room = await _apiClient.GetDefaultRoomAsync();
            _roomId = room.Id;
            RoomName = room.Name;
            IsApiConnected = true;

            Scenarios.Clear();
            foreach (var scenario in room.Scenarios)
            {
                Scenarios.Add(new ScenarioItemViewModel(scenario));
            }

            await DisposeClientsAsync();
            ConnectDevices(room.Devices);
        }
        catch (Exception ex)
        {
            IsApiConnected = false;
            IsApiOffline = true;
            ApiErrorMessage = ex.Message;
        }
    }

    private void ConnectDevices(IReadOnlyList<DeviceDto> devices)
    {
        foreach (var device in devices)
        {
            var client = new TcpDeviceClient(device.Code, device.Host, device.Port, reconnectDelayMs: 3000);
            client.Connected += OnDeviceConnected;
            client.Disconnected += OnDeviceDisconnected;
            client.TelemetryReceived += OnTelemetryReceived;
            client.FrameLogged += OnFrameLogged;
            _clients[device.Code] = client;

            switch (device.Code.ToLowerInvariant())
            {
                case "proj":
                    Projector.AttachClient(client);
                    Projector.MarkOffline();
                    break;
                case "wall":
                    VideoWall.AttachClient(client);
                    VideoWall.MarkOffline();
                    break;
                case "matrix":
                    Matrix.AttachClient(client);
                    Matrix.MarkOffline();
                    break;
                case "audio":
                    Audio.AttachClient(client);
                    Audio.MarkOffline();
                    break;
            }

            client.Start();
        }
    }

    private void OnDeviceConnected(string deviceCode)
    {
        _ = RunOnUiAsync(async () =>
        {
            if (!_clients.TryGetValue(deviceCode, out var client))
            {
                return;
            }

            var wasDisconnected = _disconnectedDevices.Remove(deviceCode);
            SetHydrating(deviceCode);
            var result = await client.SendCommandAsync("STATUS?");
            if (result.IsSuccess && result.Frame is not null)
            {
                ApplyStatusFrame(deviceCode, result.Frame);
                if (wasDisconnected)
                {
                    ShowInfo(deviceCode, $"設備 [{GetDeviceDisplayName(deviceCode)}] 已重新連線並同步最新狀態。");
                }
            }
            else if (!client.IsConnected)
            {
                _disconnectedDevices.Add(deviceCode);
                SetOffline(deviceCode);
            }
        });
    }

    private void OnDeviceDisconnected(string deviceCode)
    {
        _ = RunOnUiAsync(() =>
        {
            _disconnectedDevices.Add(deviceCode);
            SetOffline(deviceCode);
            ShowAlert(deviceCode, $"設備 [{GetDeviceDisplayName(deviceCode)}] TCP 連線中斷，系統將每 3 秒自動重連。");
            return Task.CompletedTask;
        });
    }

    private void OnTelemetryReceived(string deviceCode, AvFrame frame)
    {
        _ = RunOnUiAsync(() =>
        {
            if (deviceCode.Equals("proj", StringComparison.OrdinalIgnoreCase))
            {
                Projector.ApplyTelemetry(frame);
            }
            else if (deviceCode.Equals("wall", StringComparison.OrdinalIgnoreCase))
            {
                VideoWall.ApplyTelemetry(frame);
            }

            return Task.CompletedTask;
        });
    }

    private void OnFrameLogged(ProtocolLogEntry entry)
    {
        _logPipeline.Enqueue(entry);
    }

    private Task FlushLogBatchAsync(IReadOnlyList<ProtocolLogEntry> batch)
    {
        return RunOnUiAsync(() =>
        {
            foreach (var entry in batch)
            {
                ProtocolLogs.Insert(0, entry);
            }

            while (ProtocolLogs.Count > MaxLogEntries)
            {
                ProtocolLogs.RemoveAt(ProtocolLogs.Count - 1);
            }

            return Task.CompletedTask;
        });
    }

    [RelayCommand]
    private async Task ExecuteScenarioAsync(ScenarioItemViewModel? scenario)
    {
        if (scenario is null || IsExecutingScenario)
        {
            return;
        }

        IsExecutingScenario = true;
        foreach (var item in Scenarios)
        {
            item.IsActive = false;
            item.IsRunning = ReferenceEquals(item, scenario);
        }

        try
        {
            var report = await ScenarioMacroExecutor.ExecuteAsync(
                scenario.Steps,
                (step, _) => DispatchStepOnUiAsync(step));

            if (report.AllSucceeded)
            {
                scenario.IsActive = true;
                ShowInfo($"情境「{scenario.Name}」執行完成（跨設備並行，耗時 {report.ElapsedMs} ms）。");
            }
            else
            {
                ShowAlert($"情境「{scenario.Name}」部分成功（耗時 {report.ElapsedMs} ms）；失敗設備：{string.Join(", ", report.FailedDevices)}");
            }
        }
        finally
        {
            scenario.IsRunning = false;
            IsExecutingScenario = false;
        }
    }

    private Task<bool> DispatchStepOnUiAsync(MacroStepDto step) =>
        RunOnUiAsync(() => DispatchStepAsync(step));

    private Task<bool> DispatchStepAsync(MacroStepDto step) =>
        step.DeviceCode.ToLowerInvariant() switch
        {
            "proj" => Projector.ExecuteCommandAsync(step.Command),
            "wall" => VideoWall.ExecuteCommandAsync(step.Command),
            "matrix" => Matrix.ExecuteCommandAsync(step.Command),
            "audio" => Audio.ExecuteCommandAsync(step.Command),
            _ => Task.FromResult(false)
        };

    [RelayCommand]
    private void OpenSaveScenario()
    {
        var blockers = GetSnapshotBlockers();
        if (blockers.Count > 0)
        {
            ShowAlert($"目前無法儲存情境，請等待以下設備連線並同步完成：{string.Join(", ", blockers)}");
            return;
        }

        NewScenarioName = string.Empty;
        SaveValidationError = string.Empty;
        IsSaveDialogOpen = true;
    }

    [RelayCommand]
    private void CancelSaveScenario()
    {
        IsSaveDialogOpen = false;
        SaveValidationError = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmSaveScenarioAsync()
    {
        var trimmedName = NewScenarioName.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            SaveValidationError = "請輸入情境名稱。";
            return;
        }

        var blockers = GetSnapshotBlockers();
        if (blockers.Count > 0)
        {
            SaveValidationError = $"設備狀態未就緒：{string.Join(", ", blockers)}";
            return;
        }

        var snapshotSteps = new List<MacroStepDto>
        {
            new(1, "proj", Projector.IsPowerOn ? "PWR ON" : "PWR OFF"),
            new(2, "wall", VideoWall.IsPowerOn ? "PWR ON" : "PWR OFF"),
            new(3, "matrix", $"ROUTE {Matrix.Out1Source} OUT1"),
            new(4, "matrix", $"ROUTE {Matrix.Out2Source} OUT2"),
            new(5, "audio", $"VOL {Audio.ConfirmedVolume}"),
            new(6, "audio", Audio.IsMuted ? "MUTE ON" : "MUTE OFF")
        };

        try
        {
            var created = await _apiClient.CreateScenarioAsync(
                _roomId,
                new CreateScenarioRequest(trimmedName, snapshotSteps));

            Scenarios.Add(new ScenarioItemViewModel(created));
            IsSaveDialogOpen = false;
            SaveValidationError = string.Empty;
            ShowInfo($"已儲存自訂情境「{created.Name}」至後端資料庫。");
        }
        catch (RoomApiException ex)
        {
            SaveValidationError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task DeleteScenarioAsync(ScenarioItemViewModel? scenario)
    {
        if (scenario is null || scenario.IsBuiltIn)
        {
            return;
        }

        try
        {
            await _apiClient.DeleteScenarioAsync(_roomId, scenario.Id);
            Scenarios.Remove(scenario);
            ShowInfo($"已刪除自訂情境「{scenario.Name}」。");
        }
        catch (RoomApiException ex)
        {
            ShowAlert(ex.Message);
        }
    }

    [RelayCommand]
    private void ClearLogs()
    {
        ProtocolLogs.Clear();
    }

    [RelayCommand]
    private void DismissAlert()
    {
        ReplaceInfoAutoHideCts(null);
        AlertMessage = string.Empty;
        _alertSourceKey = null;
    }

    [RelayCommand]
    private void OpenUserGuide()
    {
        var path = ResolveUserGuidePath();
        if (path is null)
        {
            ShowAlert("找不到說明文件 user-guide.html。");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowAlert($"無法開啟說明文件：{ex.Message}");
        }
    }

    private static string? ResolveUserGuidePath()
    {
        var localCopy = Path.Combine(AppContext.BaseDirectory, "user-guide.html");
        if (File.Exists(localCopy))
        {
            return localCopy;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "user-guide.html");
            if (File.Exists(candidate))
            {
                return candidate;
            }
            dir = dir.Parent;
        }

        return null;
    }

    private List<string> GetSnapshotBlockers()
    {
        var list = new List<string>();
        if (Projector.ConnectionState != DeviceConnectionState.Synced) list.Add("投影機");
        if (VideoWall.ConnectionState != DeviceConnectionState.Synced) list.Add("電視牆");
        if (Matrix.ConnectionState != DeviceConnectionState.Synced) list.Add("訊號矩陣");
        if (Audio.ConnectionState != DeviceConnectionState.Synced) list.Add("音訊 DSP");
        return list;
    }

    private void SetHydrating(string deviceCode)
    {
        switch (deviceCode.ToLowerInvariant())
        {
            case "proj": Projector.MarkHydrating(); break;
            case "wall": VideoWall.MarkHydrating(); break;
            case "matrix": Matrix.MarkHydrating(); break;
            case "audio": Audio.MarkHydrating(); break;
        }
    }

    private void SetOffline(string deviceCode)
    {
        switch (deviceCode.ToLowerInvariant())
        {
            case "proj": Projector.MarkOffline(); break;
            case "wall": VideoWall.MarkOffline(); break;
            case "matrix": Matrix.MarkOffline(); break;
            case "audio": Audio.MarkOffline(); break;
        }
    }

    private void ApplyStatusFrame(string deviceCode, AvFrame frame)
    {
        switch (deviceCode.ToLowerInvariant())
        {
            case "proj": Projector.ApplyAckFrame(frame); break;
            case "wall": VideoWall.ApplyAckFrame(frame); break;
            case "matrix": Matrix.ApplyAckFrame(frame); break;
            case "audio": Audio.ApplyAckFrame(frame); break;
        }
    }

    private void ShowAlert(string message) => ShowAlert("general", message);

    private void ShowAlert(string sourceKey, string message)
    {
        ReplaceInfoAutoHideCts(null);
        _alertSourceKey = sourceKey;
        IsAlertError = true;
        AlertMessage = message;
    }

    private void ShowInfo(string message) => ShowInfo("general", message);

    private void ShowInfo(string sourceKey, string message)
    {
        var cts = new CancellationTokenSource();
        ReplaceInfoAutoHideCts(cts);
        _alertSourceKey = sourceKey;
        IsAlertError = false;
        AlertMessage = message;

        _ = AutoDismissInfoAsync(cts);
    }

    private void ReplaceInfoAutoHideCts(CancellationTokenSource? next)
    {
        var previous = _infoAutoHideCts;
        _infoAutoHideCts = next;
        if (previous is not null)
        {
            try { previous.Cancel(); } catch { }
            previous.Dispose();
        }
    }

    private void ClearAlertForSource(string sourceKey)
    {
        if (IsAlertError && string.Equals(_alertSourceKey, sourceKey, StringComparison.OrdinalIgnoreCase))
        {
            AlertMessage = string.Empty;
            _alertSourceKey = null;
        }
    }

    private async Task AutoDismissInfoAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(5000, cts.Token);
            if (!cts.IsCancellationRequested && !IsAlertError)
            {
                AlertMessage = string.Empty;
                _alertSourceKey = null;
            }
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer alert/info message.
        }
    }

    private string GetDeviceDisplayName(string deviceCode) =>
        deviceCode.ToLowerInvariant() switch
        {
            "proj" => Projector.DisplayName,
            "wall" => VideoWall.DisplayName,
            "matrix" => Matrix.DisplayName,
            "audio" => Audio.DisplayName,
            _ => deviceCode
        };

    private static Task<T> RunOnUiAsync<T>(Func<Task<T>> action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            return action();
        }

        return dispatcher.InvokeAsync(action).Task.Unwrap();
    }

    private static Task RunOnUiAsync(Func<Task> action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            return action();
        }

        return dispatcher.InvokeAsync(action).Task.Unwrap();
    }

    private async Task DisposeClientsAsync()
    {
        foreach (var client in _clients.Values)
        {
            client.Connected -= OnDeviceConnected;
            client.Disconnected -= OnDeviceDisconnected;
            client.TelemetryReceived -= OnTelemetryReceived;
            client.FrameLogged -= OnFrameLogged;
            await client.DisposeAsync();
        }
        _clients.Clear();
    }

    public async ValueTask DisposeAsync()
    {
        ReplaceInfoAutoHideCts(null);
        Audio.Dispose();
        await DisposeClientsAsync();
        await _logPipeline.DisposeAsync();
        _apiClient.Dispose();
    }
}
