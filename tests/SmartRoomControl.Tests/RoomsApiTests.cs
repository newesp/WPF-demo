using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using SmartRoomControl.Shared.Dtos;

namespace SmartRoomControl.Tests;

public sealed class RoomsApiTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"smartroom-test-{Guid.NewGuid():N}.db");
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = $"Data Source={_dbPath}"
                    });
                });
            });

        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();

        try
        {
            if (File.Exists(_dbPath))
            {
                File.Delete(_dbPath);
            }
        }
        catch
        {
            // Ignore temp file lock cleanup errors on Windows.
        }
    }

    [Fact]
    public async Task GetDefaultRoom_ReturnsSeededDevicesAndThreeBuiltInScenarios()
    {
        var room = await _client.GetFromJsonAsync<RoomDto>("/api/rooms/default");

        Assert.NotNull(room);
        Assert.Equal("default", room!.Id);
        Assert.Equal(4, room.Devices.Count);
        Assert.Equal(3, room.Scenarios.Count);
        Assert.All(room.Scenarios, s => Assert.True(s.IsBuiltIn));
    }

    [Fact]
    public async Task CreateScenario_AndDeleteCustomScenario_WorksAndEnforcesRules()
    {
        // 1. Empty name -> 400 BadRequest
        var badRes = await _client.PostAsJsonAsync(
            "/api/rooms/default/scenarios",
            new CreateScenarioRequest("   ", [new MacroStepDto(1, "proj", "PWR ON")]));
        Assert.Equal(HttpStatusCode.BadRequest, badRes.StatusCode);

        // 2. Valid create -> 201 Created
        var createRes = await _client.PostAsJsonAsync(
            "/api/rooms/default/scenarios",
            new CreateScenarioRequest(
                "培訓模式",
                [new MacroStepDto(1, "proj", "PWR ON"), new MacroStepDto(2, "audio", "VOL 70")]));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);

        var created = await createRes.Content.ReadFromJsonAsync<ScenarioDto>();
        Assert.NotNull(created);
        Assert.False(created!.IsBuiltIn);
        Assert.Equal("培訓模式", created.Name);

        // 3. Duplicate name (case-insensitive) -> 409 Conflict
        var dupRes = await _client.PostAsJsonAsync(
            "/api/rooms/default/scenarios",
            new CreateScenarioRequest("簡報模式", [new MacroStepDto(1, "proj", "PWR ON")]));
        Assert.Equal(HttpStatusCode.Conflict, dupRes.StatusCode);

        // 4. Delete built-in -> 403 Forbidden
        var room = await _client.GetFromJsonAsync<RoomDto>("/api/rooms/default");
        var builtInId = room!.Scenarios.First(s => s.IsBuiltIn).Id;
        var forbiddenRes = await _client.DeleteAsync($"/api/rooms/default/scenarios/{builtInId}");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRes.StatusCode);

        // 5. Delete custom -> 204 NoContent
        var deleteRes = await _client.DeleteAsync($"/api/rooms/default/scenarios/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteRes.StatusCode);
    }
}
