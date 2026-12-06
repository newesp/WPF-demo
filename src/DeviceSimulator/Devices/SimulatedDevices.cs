using SmartRoomControl.Shared.Models;
using SmartRoomControl.Shared.Protocol;

namespace SmartRoomControl.DeviceSimulator.Devices;

public sealed class DisplaySimulatedDevice : ISimulatedDevice
{
    private readonly object _lock = new();
    private bool _isPowerOn;
    private int _temperatureC;

    public DisplaySimulatedDevice(string code, string displayName, DeviceType type, int initialTempC)
    {
        Code = code;
        DisplayName = displayName;
        Type = type;
        _temperatureC = initialTempC;
    }

    public string Code { get; }
    public string DisplayName { get; }
    public DeviceType Type { get; }
    public bool SupportsTelemetry => true;

    public void SetTemperature(int celsius)
    {
        lock (_lock)
        {
            _temperatureC = celsius;
        }
    }

    public string ProcessCommand(string command)
    {
        var tokens = command.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return "ERR EMPTY_COMMAND";
        }

        lock (_lock)
        {
            var op = tokens[0].ToUpperInvariant();
            if (op == "STATUS?")
            {
                return BuildOkStatusLocked();
            }

            if (op == "PWR" && tokens.Length == 2)
            {
                var arg = tokens[1].ToUpperInvariant();
                if (arg == "ON")
                {
                    _isPowerOn = true;
                    return BuildOkStatusLocked();
                }

                if (arg == "OFF")
                {
                    _isPowerOn = false;
                    return BuildOkStatusLocked();
                }
            }

            return "ERR INVALID_COMMAND";
        }
    }

    public string GetStatusSummary()
    {
        lock (_lock)
        {
            var pwr = _isPowerOn ? "ON" : "OFF";
            return $"PWR={pwr}, TEMP={_temperatureC}C";
        }
    }

    public string? BuildTelemetryEvent()
    {
        lock (_lock)
        {
            return _temperatureC >= AvProtocol.OverheatThresholdC
                ? $"EVT TEMP={_temperatureC}C OVERHEAT"
                : $"EVT TEMP={_temperatureC}C";
        }
    }

    private string BuildOkStatusLocked()
    {
        var pwr = _isPowerOn ? "ON" : "OFF";
        return $"OK PWR={pwr} TEMP={_temperatureC}C";
    }
}

public sealed class MatrixSwitcherDevice : ISimulatedDevice
{
    private readonly object _lock = new();
    private string _out1 = "IN1";
    private string _out2 = "IN3";

    private static readonly HashSet<string> ValidInputs = ["IN1", "IN2", "IN3"];

    public string Code => "matrix";
    public string DisplayName => "訊號矩陣 (Extron DXP)";
    public DeviceType Type => DeviceType.MatrixSwitcher;
    public bool SupportsTelemetry => false;

    public string ProcessCommand(string command)
    {
        var tokens = command.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return "ERR EMPTY_COMMAND";
        }

        lock (_lock)
        {
            var op = tokens[0].ToUpperInvariant();
            if (op == "STATUS?")
            {
                return $"OK OUT1={_out1} OUT2={_out2}";
            }

            if (op == "ROUTE" && tokens.Length == 3)
            {
                var input = tokens[1].ToUpperInvariant();
                var output = tokens[2].ToUpperInvariant();

                if (!ValidInputs.Contains(input))
                {
                    return "ERR INVALID_INPUT";
                }

                if (output == "OUT1")
                {
                    _out1 = input;
                    return $"OK ROUTE OUT1={_out1} OUT2={_out2}";
                }

                if (output == "OUT2")
                {
                    _out2 = input;
                    return $"OK ROUTE OUT1={_out1} OUT2={_out2}";
                }

                return "ERR INVALID_OUTPUT";
            }

            return "ERR INVALID_COMMAND";
        }
    }

    public string GetStatusSummary()
    {
        lock (_lock)
        {
            return $"OUT1={_out1}, OUT2={_out2}";
        }
    }

    public string? BuildTelemetryEvent() => null;
}

public sealed class AudioDspDevice : ISimulatedDevice
{
    private readonly object _lock = new();
    private int _volume = 50;
    private bool _isMuted;

    public string Code => "audio";
    public string DisplayName => "音訊處理器 (Biamp Tesira)";
    public DeviceType Type => DeviceType.AudioDsp;
    public bool SupportsTelemetry => false;

    public string ProcessCommand(string command)
    {
        var tokens = command.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return "ERR EMPTY_COMMAND";
        }

        lock (_lock)
        {
            var op = tokens[0].ToUpperInvariant();
            if (op == "STATUS?")
            {
                return BuildOkStatusLocked();
            }

            if (op == "VOL" && tokens.Length == 2 && int.TryParse(tokens[1], out var vol))
            {
                if (vol < 0 || vol > 100)
                {
                    return "ERR INVALID_RANGE";
                }

                _volume = vol;
                return BuildOkStatusLocked();
            }

            if (op == "MUTE" && tokens.Length == 2)
            {
                var arg = tokens[1].ToUpperInvariant();
                if (arg == "ON")
                {
                    _isMuted = true;
                    return BuildOkStatusLocked();
                }

                if (arg == "OFF")
                {
                    _isMuted = false;
                    return BuildOkStatusLocked();
                }
            }

            return "ERR INVALID_COMMAND";
        }
    }

    public string GetStatusSummary()
    {
        lock (_lock)
        {
            return $"VOL={_volume}, MUTE={(_isMuted ? "ON" : "OFF")}";
        }
    }

    public string? BuildTelemetryEvent() => null;

    private string BuildOkStatusLocked()
    {
        var mute = _isMuted ? "ON" : "OFF";
        return $"OK VOL={_volume} MUTE={mute}";
    }
}
