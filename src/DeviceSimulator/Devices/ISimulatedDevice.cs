using SmartRoomControl.Shared.Models;

namespace SmartRoomControl.DeviceSimulator.Devices;

public interface ISimulatedDevice
{
    string Code { get; }
    string DisplayName { get; }
    DeviceType Type { get; }
    bool SupportsTelemetry { get; }

    string ProcessCommand(string command);
    string GetStatusSummary();
    string? BuildTelemetryEvent();
}
