using SmartRoomControl.Shared.Models;

namespace SmartRoomControl.Shared.Dtos;

public sealed record RoomDto(
    string Id,
    string Name,
    IReadOnlyList<DeviceDto> Devices,
    IReadOnlyList<ScenarioDto> Scenarios);

public sealed record DeviceDto(
    string Code,
    string DisplayName,
    DeviceType Type,
    string Host,
    int Port);

public sealed record ScenarioDto(
    int Id,
    string Name,
    bool IsBuiltIn,
    IReadOnlyList<MacroStepDto> Steps);

public sealed record MacroStepDto(
    int Order,
    string DeviceCode,
    string Command);

public sealed record CreateScenarioRequest(
    string Name,
    IReadOnlyList<MacroStepDto> Steps);
