namespace SmartRoomControl.Shared.Networking;

public sealed record ProtocolLogEntry(
    DateTime Timestamp,
    string DeviceCode,
    string Direction,
    string Payload,
    long? RttMs);
