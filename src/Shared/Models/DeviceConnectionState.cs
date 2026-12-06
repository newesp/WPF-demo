namespace SmartRoomControl.Shared.Models;

/// <summary>
/// Synchronization and connectivity lifecycle state for a single controllable device.
/// </summary>
public enum DeviceConnectionState
{
    Offline,
    Hydrating,
    Synced,
    Pending,
    Error
}
