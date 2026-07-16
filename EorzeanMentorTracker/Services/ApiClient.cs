using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace EorzeanMentorTracker.Services;

/// <summary>Matches the Eorzean Ledger backend's `LogPayload` JSON shape exactly (snake_case, no rename_all).</summary>
public sealed record PluginRunPayload(
    [property: JsonPropertyName("duty_name")] string DutyName,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("job")] string? Job,
    [property: JsonPropertyName("duration_minutes")] int? DurationMinutes,
    [property: JsonPropertyName("duration_seconds")] int? DurationSeconds,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("commendations")] int Commendations);

public sealed record PluginBaselinePayload(
    [property: JsonPropertyName("baseline_clears")] int BaselineClears);

public sealed record PluginMeResponse(
    [property: JsonPropertyName("character_name")] string CharacterName,
    [property: JsonPropertyName("baseline_set")] bool BaselineSet);

/// <summary>
/// Talks to Eorzean Ledger's plugin-token-authenticated endpoints. Runs that fail to submit
/// (site unreachable, etc.) are queued to disk and retried, so nothing is lost across restarts.
/// </summary>
public sealed class ApiClient : IDisposable
{
    private readonly HttpClient http = new();
    private readonly string queueFilePath;
    private readonly List<PluginRunPayload> pendingQueue = [];
    private readonly object queueLock = new();

    public ApiClient()
    {
        var configDir = Plugin.PluginInterface.ConfigDirectory;
        configDir.Create();
        queueFilePath = Path.Combine(configDir.FullName, "pending-runs.json");
        LoadQueue();
    }

    public void Dispose() => http.Dispose();

    public int PendingCount
    {
        get { lock (queueLock) return pendingQueue.Count; }
    }

    public async Task SubmitRunAsync(PluginRunPayload payload)
    {
        if (await TrySendRunAsync(payload))
            return;

        lock (queueLock)
        {
            pendingQueue.Add(payload);
            SaveQueue();
        }
    }

    /// <summary>Retries any queued runs left over from a previous failed submission.</summary>
    public async Task FlushQueueAsync()
    {
        List<PluginRunPayload> snapshot;
        lock (queueLock)
            snapshot = new List<PluginRunPayload>(pendingQueue);

        foreach (var payload in snapshot)
        {
            if (!await TrySendRunAsync(payload))
                continue;

            lock (queueLock)
                pendingQueue.Remove(payload);
        }

        lock (queueLock)
            SaveQueue();
    }

    public async Task<(bool Success, string? Error)> SubmitBaselineAsync(int clears)
    {
        try
        {
            using var request = BuildRequest(HttpMethod.Put, "plugin/baseline");
            request.Content = JsonContent.Create(new PluginBaselinePayload(clears));
            using var response = await http.SendAsync(request);
            if (response.IsSuccessStatusCode)
                return (true, null);
            return (false, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, PluginMeResponse? Me, string? Error)> VerifyTokenAsync()
    {
        try
        {
            using var request = BuildRequest(HttpMethod.Get, "plugin/me");
            using var response = await http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                return (false, null, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");

            var me = await response.Content.ReadFromJsonAsync<PluginMeResponse>();
            return (true, me, null);
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    private async Task<bool> TrySendRunAsync(PluginRunPayload payload)
    {
        try
        {
            using var request = BuildRequest(HttpMethod.Post, "plugin/runs");
            request.Content = JsonContent.Create(payload);
            using var response = await http.SendAsync(request);
            if (response.IsSuccessStatusCode)
                return true;

            Plugin.Log.Warning($"[EorzeanMentorTracker] Run submission failed ({(int)response.StatusCode}), queueing for retry.");
            return false;
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[EorzeanMentorTracker] Run submission threw, queueing for retry.");
            return false;
        }
    }

    private HttpRequestMessage BuildRequest(HttpMethod method, string relativePath)
    {
        var baseUrl = Plugin.Configuration.ApiBaseUrl.TrimEnd('/');
        var request = new HttpRequestMessage(method, $"{baseUrl}/{relativePath}");
        if (!string.IsNullOrEmpty(Plugin.Configuration.PluginToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Plugin.Configuration.PluginToken);
        return request;
    }

    private void LoadQueue()
    {
        try
        {
            if (!File.Exists(queueFilePath))
                return;

            var json = File.ReadAllText(queueFilePath);
            var items = JsonSerializer.Deserialize<List<PluginRunPayload>>(json);
            if (items != null)
                pendingQueue.AddRange(items);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[EorzeanMentorTracker] Failed to load pending run queue.");
        }
    }

    private void SaveQueue()
    {
        try
        {
            File.WriteAllText(queueFilePath, JsonSerializer.Serialize(pendingQueue));
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[EorzeanMentorTracker] Failed to persist pending run queue.");
        }
    }
}
