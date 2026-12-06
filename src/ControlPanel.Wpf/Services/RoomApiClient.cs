using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using SmartRoomControl.Shared.Dtos;

namespace SmartRoomControl.Wpf.Services;

public sealed class RoomApiException(string message, HttpStatusCode? statusCode = null)
    : Exception(message)
{
    public HttpStatusCode? StatusCode { get; } = statusCode;
}

public sealed class RoomApiClient : IDisposable
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public RoomApiClient(string? baseUrl = null)
    {
        var resolvedUrl = baseUrl
            ?? Environment.GetEnvironmentVariable("SMARTROOM_API_URL")
            ?? "http://localhost:5100";

        _http = new HttpClient
        {
            BaseAddress = new Uri(resolvedUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(5)
        };
    }

    public string BaseUrl => _http.BaseAddress?.ToString().TrimEnd('/') ?? "http://localhost:5100";

    public async Task<RoomDto> GetDefaultRoomAsync(CancellationToken ct = default)
    {
        try
        {
            var room = await _http.GetFromJsonAsync<RoomDto>("api/rooms/default", JsonOptions, ct);
            return room ?? throw new RoomApiException("API returned empty room payload.");
        }
        catch (HttpRequestException ex)
        {
            throw new RoomApiException($"無法連線至 Web API ({BaseUrl}): {ex.Message}", ex.StatusCode);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new RoomApiException($"連線 Web API 逾時 ({BaseUrl}): {ex.Message}");
        }
    }

    public async Task<ScenarioDto> CreateScenarioAsync(
        string roomId,
        CreateScenarioRequest request,
        CancellationToken ct = default)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsJsonAsync($"api/rooms/{roomId}/scenarios", request, JsonOptions, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new RoomApiException($"儲存情境失敗：{ex.Message}");
        }

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            throw new RoomApiException($"情境名稱「{request.Name}」已存在，請使用其他名稱。", HttpStatusCode.Conflict);
        }

        if (!response.IsSuccessStatusCode)
        {
            var errText = await TryReadErrorAsync(response, ct);
            throw new RoomApiException(errText ?? $"儲存情境失敗 ({(int)response.StatusCode})。", response.StatusCode);
        }

        var created = await response.Content.ReadFromJsonAsync<ScenarioDto>(JsonOptions, ct);
        return created ?? throw new RoomApiException("API 未回傳建立後的情境資料。");
    }

    public async Task DeleteScenarioAsync(string roomId, int scenarioId, CancellationToken ct = default)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.DeleteAsync($"api/rooms/{roomId}/scenarios/{scenarioId}", ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new RoomApiException($"刪除情境失敗：{ex.Message}");
        }

        if (!response.IsSuccessStatusCode)
        {
            var errText = await TryReadErrorAsync(response, ct);
            throw new RoomApiException(errText ?? $"刪除情境失敗 ({(int)response.StatusCode})。", response.StatusCode);
        }
    }

    private static async Task<string?> TryReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var doc = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(ct),
                cancellationToken: ct);
            if (doc.RootElement.TryGetProperty("error", out var errorProp))
            {
                return errorProp.GetString();
            }
        }
        catch
        {
            // Ignore malformed error body.
        }

        return null;
    }

    public void Dispose() => _http.Dispose();
}
