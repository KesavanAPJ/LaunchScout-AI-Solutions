using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LaunchScout.Web.Services;

public class AiServiceOptions
{
    public string BaseUrl { get; set; } = "http://localhost:8000";
    public int TimeoutSeconds { get; set; } = 30;
}

public class AiServiceException(string message, Exception? inner = null) : Exception(message, inner);

// ---- DTOs matching the FastAPI JSON (snake_case) ----
public record StartResearchDto(string BusinessIdea, string Domain, string City, string TargetCustomer, string? KnownCompetitors);
public record JobCreatedDto(string JobId, string Status);
public record AgentStepDto(int Seq, string Agent, string Message, DateTime Timestamp);
public record JobStatusDto(string JobId, string Status, string? CurrentAgent, int TotalSteps, List<AgentStepDto> Steps, string? Error, DateTime CreatedAt, DateTime? FinishedAt);
public record CompetitorDto(string Name, string Price, string Channel, string Strength, string Weakness, string SourceUrl);
public record ReportDto(string JobId, string Markdown, List<CompetitorDto> Competitors, string MarketGap, string Positioning);
public record HealthDto(string Status, string Model, bool GeminiKeyLoaded, string SearchProvider);

/// <summary>Typed HttpClient for the Python FastAPI AI service.</summary>
public class AiServiceClient(HttpClient http, ILogger<AiServiceClient> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public async Task<HealthDto?> GetHealthAsync(CancellationToken ct = default)
    {
        try
        {
            return await http.GetFromJsonAsync<HealthDto>("health", Json, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogDebug(ex, "AI service health check failed");
            return null;
        }
    }

    public async Task<string> StartResearchAsync(StartResearchDto request, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.PostAsJsonAsync("api/research", request, Json, ct));
        await EnsureSuccessAsync(response, ct);
        var created = await response.Content.ReadFromJsonAsync<JobCreatedDto>(Json, ct);
        return created?.JobId ?? throw new AiServiceException("AI service returned no job id.");
    }

    /// <summary>Returns null when the AI service no longer knows the job (404).</summary>
    public async Task<JobStatusDto?> GetStatusAsync(string jobId, int since, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.GetAsync($"api/research/{Uri.EscapeDataString(jobId)}?since={since}", ct));
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<JobStatusDto>(Json, ct);
    }

    public async Task<ReportDto> GetReportAsync(string jobId, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.GetAsync($"api/research/{Uri.EscapeDataString(jobId)}/report", ct));
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ReportDto>(Json, ct)
               ?? throw new AiServiceException("AI service returned an empty report.");
    }

    public async Task<byte[]> RenderPdfAsync(string markdown, string title, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.PostAsJsonAsync("api/pdf", new { markdown, title }, Json, ct));
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private static async Task<HttpResponseMessage> SendAsync(Func<Task<HttpResponseMessage>> send)
    {
        try
        {
            return await send();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new AiServiceException("The AI service is not reachable. Is FastAPI running on its configured URL?", ex);
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        var body = await response.Content.ReadAsStringAsync(ct);
        var detail = body;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("detail", out var d)) detail = d.ToString();
        }
        catch (JsonException) { /* not JSON, keep raw body */ }
        throw new AiServiceException($"AI service error {(int)response.StatusCode}: {detail}");
    }
}
