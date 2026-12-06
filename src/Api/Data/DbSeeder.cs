using Microsoft.EntityFrameworkCore;
using SmartRoomControl.Shared.Models;

namespace SmartRoomControl.Api.Data;

public static class DbSeeder
{
    public const string DefaultRoomId = "default";

    public static async Task SeedAsync(RoomDbContext db)
    {
        if (await db.Rooms.AnyAsync(r => r.Id == DefaultRoomId))
        {
            return;
        }

        var room = new RoomEntity
        {
            Id = DefaultRoomId,
            Name = "旗艦戰情室 A1",
            Devices =
            [
                new DeviceEntity
                {
                    RoomId = DefaultRoomId,
                    Code = "proj",
                    DisplayName = "主投影機 (Extron)",
                    Type = DeviceType.Projector,
                    Host = "127.0.0.1",
                    Port = 5001
                },
                new DeviceEntity
                {
                    RoomId = DefaultRoomId,
                    Code = "wall",
                    DisplayName = "LED 電視牆",
                    Type = DeviceType.VideoWall,
                    Host = "127.0.0.1",
                    Port = 5002
                },
                new DeviceEntity
                {
                    RoomId = DefaultRoomId,
                    Code = "matrix",
                    DisplayName = "訊號矩陣 (Extron DXP)",
                    Type = DeviceType.MatrixSwitcher,
                    Host = "127.0.0.1",
                    Port = 5003
                },
                new DeviceEntity
                {
                    RoomId = DefaultRoomId,
                    Code = "audio",
                    DisplayName = "音訊處理器 (Biamp Tesira)",
                    Type = DeviceType.AudioDsp,
                    Host = "127.0.0.1",
                    Port = 5004
                }
            ],
            Scenarios =
            [
                new ScenarioEntity
                {
                    RoomId = DefaultRoomId,
                    Name = "簡報模式",
                    IsBuiltIn = true,
                    Steps =
                    [
                        new MacroStepEntity { Order = 1, DeviceCode = "proj", Command = "PWR ON" },
                        new MacroStepEntity { Order = 2, DeviceCode = "wall", Command = "PWR OFF" },
                        new MacroStepEntity { Order = 3, DeviceCode = "matrix", Command = "ROUTE IN1 OUT1" },
                        new MacroStepEntity { Order = 4, DeviceCode = "audio", Command = "VOL 50" },
                        new MacroStepEntity { Order = 5, DeviceCode = "audio", Command = "MUTE OFF" }
                    ]
                },
                new ScenarioEntity
                {
                    RoomId = DefaultRoomId,
                    Name = "視訊會議",
                    IsBuiltIn = true,
                    Steps =
                    [
                        new MacroStepEntity { Order = 1, DeviceCode = "proj", Command = "PWR ON" },
                        new MacroStepEntity { Order = 2, DeviceCode = "wall", Command = "PWR ON" },
                        new MacroStepEntity { Order = 3, DeviceCode = "matrix", Command = "ROUTE IN1 OUT1" },
                        new MacroStepEntity { Order = 4, DeviceCode = "matrix", Command = "ROUTE IN3 OUT2" },
                        new MacroStepEntity { Order = 5, DeviceCode = "audio", Command = "VOL 65" },
                        new MacroStepEntity { Order = 6, DeviceCode = "audio", Command = "MUTE OFF" }
                    ]
                },
                new ScenarioEntity
                {
                    RoomId = DefaultRoomId,
                    Name = "全部關閉",
                    IsBuiltIn = true,
                    Steps =
                    [
                        new MacroStepEntity { Order = 1, DeviceCode = "proj", Command = "PWR OFF" },
                        new MacroStepEntity { Order = 2, DeviceCode = "wall", Command = "PWR OFF" },
                        new MacroStepEntity { Order = 3, DeviceCode = "audio", Command = "VOL 0" },
                        new MacroStepEntity { Order = 4, DeviceCode = "audio", Command = "MUTE ON" }
                    ]
                }
            ]
        };

        db.Rooms.Add(room);
        await db.SaveChangesAsync();
    }
}
