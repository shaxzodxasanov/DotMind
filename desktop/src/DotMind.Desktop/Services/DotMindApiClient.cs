// HTTP client for the FastAPI backend. Plain HttpClient + System.Text.Json so
// there is no Refit / RestSharp dependency to keep the build lean.
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DotMind.Core;

namespace DotMind.Desktop.Services;

public sealed class DotMindApiClient
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions Json = JsonContext.Default;

    public DotMindApiClient(HttpClient http) => _http = http;

    public Uri BaseAddress => _http.BaseAddress ?? new Uri("http://localhost:8000");

    public async Task<HealthResponse?> GetHealthAsync(CancellationToken ct = default)
        => await GetAsync<HealthResponse>("/api/health", ct);

    public async Task<List<DocumentRead>> ListDocumentsAsync(CancellationToken ct = default)
        => await GetAsync<List<DocumentRead>>("/api/documents", ct) ?? new();

    public async Task<DocumentUploadResponse?> UploadDocumentAsync(
        string filePath, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(filePath);
        using var content = new MultipartFormDataContent();
        var file = new StreamContent(stream);
        file.Headers.ContentType = new MediaTypeHeaderValue(GuessMimeType(filePath));
        content.Add(file, "file", Path.GetFileName(filePath));
        var resp = await _http.PostAsync("/api/documents", content, ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<DocumentUploadResponse>(Json, ct);
    }

    public async Task<BrailleTranslateResponse?> TranslateAsync(
        BrailleTranslateRequest req, CancellationToken ct = default)
        => await PostAsync<BrailleTranslateRequest, BrailleTranslateResponse>(
            "/api/braille/translate", req, ct);

    public async Task<BrailleJobRead?> RunPipelineAsync(
        Guid documentId, PipelineRunRequest req, CancellationToken ct = default)
        => await PostAsync<PipelineRunRequest, BrailleJobRead>(
            $"/api/braille/run/{documentId}", req, ct);

    public async Task<BrailleJobRead?> GetJobAsync(Guid jobId, CancellationToken ct = default)
        => await GetAsync<BrailleJobRead>($"/api/braille/jobs/{jobId}", ct);

    public async Task<List<BrailleJobRead>> ListJobsAsync(CancellationToken ct = default)
        => await GetAsync<List<BrailleJobRead>>("/api/braille/jobs", ct) ?? new();

    public async Task<ImageDescriptionResponse?> DescribeImageAsync(
        string filePath, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(filePath);
        using var content = new MultipartFormDataContent();
        var file = new StreamContent(stream);
        file.Headers.ContentType = new MediaTypeHeaderValue(GuessMimeType(filePath));
        content.Add(file, "file", Path.GetFileName(filePath));
        var resp = await _http.PostAsync("/api/image/describe", content, ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<ImageDescriptionResponse>(Json, ct);
    }

    public async Task<TableResponse?> DetectTablesAsync(
        Guid documentId, CancellationToken ct = default)
        => await PostAsync<object, TableResponse>(
            $"/api/tables/{documentId}", new { }, ct);

    public async Task<UserSettingsRead?> GetSettingsAsync(CancellationToken ct = default)
        => await GetAsync<UserSettingsRead>("/api/settings", ct);

    public async Task<UserSettingsRead?> UpdateSettingsAsync(
        UserSettingsUpdate patch, CancellationToken ct = default)
    {
        var resp = await _http.PatchAsJsonAsync("/api/settings", patch, Json, ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<UserSettingsRead>(Json, ct);
    }

    public async Task<Stream> ExportAsync(Guid jobId, string format, CancellationToken ct = default)
    {
        var resp = await _http.GetAsync($"/api/export/{jobId}?format={format}", ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStreamAsync(ct);
    }

    public async Task<Stream?> SynthesizeAsync(
        string text, string voice = "uz-UZ-MadinaNeural", double speed = 1.0,
        CancellationToken ct = default)
    {
        var body = new { text, voice, speed };
        var resp = await _http.PostAsJsonAsync("/api/tts", body, Json, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadAsStreamAsync(ct);
    }

    // -- helpers -----------------------------------------------------------

    private async Task<T?> GetAsync<T>(string path, CancellationToken ct)
    {
        try
        {
            var resp = await _http.GetAsync(path, ct);
            if (!resp.IsSuccessStatusCode) return default;
            return await resp.Content.ReadFromJsonAsync<T>(Json, ct);
        }
        catch (HttpRequestException) { return default; }
        catch (TaskCanceledException) { return default; }
    }

    private async Task<TResp?> PostAsync<TReq, TResp>(string path, TReq body, CancellationToken ct)
    {
        var resp = await _http.PostAsJsonAsync(path, body, Json, ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<TResp>(Json, ct);
    }

    private static string GuessMimeType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".pdf"  => "application/pdf",
        ".png"  => "image/png",
        ".jpg"  => "image/jpeg",
        ".jpeg" => "image/jpeg",
        ".gif"  => "image/gif",
        ".webp" => "image/webp",
        ".bmp"  => "image/bmp",
        ".tif"  => "image/tiff",
        ".tiff" => "image/tiff",
        ".txt"  => "text/plain",
        ".md"   => "text/markdown",
        _       => "application/octet-stream",
    };
}
