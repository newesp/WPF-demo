using SmartRoomControl.Shared.Protocol;

namespace SmartRoomControl.Shared.Networking;

public sealed record CommandResult(
    bool IsSuccess,
    AvFrame? Frame,
    string? ErrorMessage,
    long ElapsedMs,
    bool IsTimeout);
