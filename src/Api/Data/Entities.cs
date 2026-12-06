using SmartRoomControl.Shared.Models;

namespace SmartRoomControl.Api.Data;

public sealed class RoomEntity
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<DeviceEntity> Devices { get; set; } = [];
    public List<ScenarioEntity> Scenarios { get; set; } = [];
}

public sealed class DeviceEntity
{
    public int Id { get; set; }
    public string RoomId { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public DeviceType Type { get; set; }
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; }

    public RoomEntity? Room { get; set; }
}

public sealed class ScenarioEntity
{
    public int Id { get; set; }
    public string RoomId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsBuiltIn { get; set; }
    public List<MacroStepEntity> Steps { get; set; } = [];

    public RoomEntity? Room { get; set; }
}

public sealed class MacroStepEntity
{
    public int Id { get; set; }
    public int ScenarioId { get; set; }
    public int Order { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string Command { get; set; } = string.Empty;

    public ScenarioEntity? Scenario { get; set; }
}
