using Microsoft.EntityFrameworkCore;
using SmartRoomControl.Api.Data;
using SmartRoomControl.Shared.Dtos;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=smartroom.db";
builder.Services.AddDbContext<RoomDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RoomDbContext>();
    await db.Database.EnsureCreatedAsync();
    await DbSeeder.SeedAsync(db);
}

app.UseSwagger();
app.UseSwaggerUI();

app.MapGet("/api/rooms/default", async (RoomDbContext db) =>
{
    var room = await db.Rooms
        .AsNoTracking()
        .Include(r => r.Devices)
        .Include(r => r.Scenarios)
        .ThenInclude(s => s.Steps)
        .FirstOrDefaultAsync(r => r.Id == DbSeeder.DefaultRoomId);

    if (room is null)
    {
        return Results.NotFound(new { error = "Default room profile was not found." });
    }

    var dto = new RoomDto(
        room.Id,
        room.Name,
        room.Devices
            .OrderBy(d => d.Port)
            .Select(d => new DeviceDto(d.Code, d.DisplayName, d.Type, d.Host, d.Port))
            .ToList(),
        room.Scenarios
            .OrderByDescending(s => s.IsBuiltIn)
            .ThenBy(s => s.Id)
            .Select(MapScenario)
            .ToList());

    return Results.Ok(dto);
})
.WithName("GetDefaultRoom")
.Produces<RoomDto>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status404NotFound);

app.MapPost("/api/rooms/{roomId}/scenarios", async (
    string roomId,
    CreateScenarioRequest request,
    RoomDbContext db) =>
{
    var roomExists = await db.Rooms.AnyAsync(r => r.Id == roomId);
    if (!roomExists)
    {
        return Results.NotFound(new { error = $"Room '{roomId}' was not found." });
    }

    var trimmedName = (request.Name ?? string.Empty).Trim();
    if (string.IsNullOrWhiteSpace(trimmedName))
    {
        return Results.BadRequest(new { error = "Scenario name is required." });
    }

    if (request.Steps is null || request.Steps.Count == 0)
    {
        return Results.BadRequest(new { error = "Scenario must contain at least one macro step." });
    }

    var existingNames = await db.Scenarios
        .Where(s => s.RoomId == roomId)
        .Select(s => s.Name)
        .ToListAsync();

    if (existingNames.Any(n => string.Equals(n, trimmedName, StringComparison.OrdinalIgnoreCase)))
    {
        return Results.Conflict(new { error = $"Scenario '{trimmedName}' already exists." });
    }

    var scenario = new ScenarioEntity
    {
        RoomId = roomId,
        Name = trimmedName,
        IsBuiltIn = false,
        Steps = request.Steps
            .OrderBy(st => st.Order)
            .Select((st, idx) => new MacroStepEntity
            {
                Order = idx + 1,
                DeviceCode = st.DeviceCode.Trim(),
                Command = st.Command.Trim()
            })
            .ToList()
    };

    db.Scenarios.Add(scenario);
    await db.SaveChangesAsync();

    var createdDto = MapScenario(scenario);
    return Results.Created($"/api/rooms/{roomId}/scenarios/{scenario.Id}", createdDto);
})
.WithName("CreateScenario")
.Produces<ScenarioDto>(StatusCodes.Status201Created)
.Produces(StatusCodes.Status400BadRequest)
.Produces(StatusCodes.Status404NotFound)
.Produces(StatusCodes.Status409Conflict);

app.MapDelete("/api/rooms/{roomId}/scenarios/{scenarioId:int}", async (
    string roomId,
    int scenarioId,
    RoomDbContext db) =>
{
    var scenario = await db.Scenarios
        .FirstOrDefaultAsync(s => s.RoomId == roomId && s.Id == scenarioId);

    if (scenario is null)
    {
        return Results.NotFound(new { error = $"Scenario '{scenarioId}' was not found in room '{roomId}'." });
    }

    if (scenario.IsBuiltIn)
    {
        return Results.Json(
            new { error = "Built-in scenarios cannot be deleted." },
            statusCode: StatusCodes.Status403Forbidden);
    }

    db.Scenarios.Remove(scenario);
    await db.SaveChangesAsync();
    return Results.NoContent();
})
.WithName("DeleteScenario")
.Produces(StatusCodes.Status204NoContent)
.Produces(StatusCodes.Status403Forbidden)
.Produces(StatusCodes.Status404NotFound);

app.Run();

static ScenarioDto MapScenario(ScenarioEntity scenario) =>
    new(
        scenario.Id,
        scenario.Name,
        scenario.IsBuiltIn,
        scenario.Steps
            .OrderBy(st => st.Order)
            .Select(st => new MacroStepDto(st.Order, st.DeviceCode, st.Command))
            .ToList());

public partial class Program { }
