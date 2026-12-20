using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace EorzeanLedger.Services;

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

/// <summary>Public `GET mounts` entry. `id` is the game's Mount row id.</summary>
public sealed record MountInfo(
    [property: JsonPropertyName("id")] uint Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("acquisition_method")] string AcquisitionMethod,
    [property: JsonPropertyName("patch")] string Patch,
    [property: JsonPropertyName("source_categories")] string[] SourceCategories);

public sealed record PluginMountsResponse(
    [property: JsonPropertyName("collected_ids")] uint[] CollectedIds,
    [property: JsonPropertyName("last_synced_at")] DateTimeOffset? LastSyncedAt);

public sealed record PluginMountsPayload(
    [property: JsonPropertyName("collected_ids")] uint[] CollectedIds);

public sealed record PluginMountsPushResponse(
    [property: JsonPropertyName("newly_collected_count")] int NewlyCollectedCount,
    [property: JsonPropertyName("unknown_ids")] uint[] UnknownIds);

public sealed record PluginFishPayload(
    [property: JsonPropertyName("caught_ids")] uint[] CaughtIds);

public sealed record PluginFishResponse(
    [property: JsonPropertyName("caught_ids")] uint[] CaughtIds,
    [property: JsonPropertyName("last_synced_at")] DateTimeOffset? LastSyncedAt);

public sealed record PluginFishPushResponse(
    [property: JsonPropertyName("newly_caught_count")] int NewlyCaughtCount,
    [property: JsonPropertyName("unknown_ids")] uint[] UnknownIds);

/// <summary>Public `GET beastmaster/monsters` entry: the community spawn data the game lacks.</summary>
public sealed record BeastReference(
    [property: JsonPropertyName("slot_number")] int SlotNumber,
    [property: JsonPropertyName("game_id")] uint? GameId,
    [property: JsonPropertyName("capture_method")] string? CaptureMethod,
    [property: JsonPropertyName("map_x")] float? MapX,
    [property: JsonPropertyName("map_y")] float? MapY);

public sealed record BeastExpansion(
    [property: JsonPropertyName("expansion")] string Expansion,
    [property: JsonPropertyName("monsters")] BeastReference[] Monsters);

public sealed record PluginBeastmasterPayload(
    [property: JsonPropertyName("captured_ids")] uint[] CapturedIds);

/// <summary>Ids are XBMPet row ids.</summary>
public sealed record PluginBeastmasterResponse(
    [property: JsonPropertyName("captured_ids")] uint[] CapturedIds,
    [property: JsonPropertyName("last_synced_at")] DateTimeOffset? LastSyncedAt);

public sealed record PluginBeastmasterPushResponse(
    [property: JsonPropertyName("newly_captured_count")] int NewlyCapturedCount,
    [property: JsonPropertyName("unknown_ids")] uint[] UnknownIds);

public sealed record BiteReport(
    [property: JsonPropertyName("fish_id")] uint FishId,
    [property: JsonPropertyName("bait_id")] uint BaitId,
    [property: JsonPropertyName("bite_ms")] int BiteMs,
    [property: JsonPropertyName("tug")] string? Tug);

public sealed record PluginBitesPayload(
    [property: JsonPropertyName("bites")] BiteReport[] Bites);

public sealed record PluginBitesResponse(
    [property: JsonPropertyName("accepted")] int Accepted);

public sealed record MentorRun(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("duty_name")] string DutyName,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("job")] string? Job,
    [property: JsonPropertyName("duration_minutes")] int? DurationMinutes,
    [property: JsonPropertyName("duration_seconds")] int? DurationSeconds,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("commendations")] int Commendations,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

public sealed record PluginMentorResponse(
    [property: JsonPropertyName("character_name")] string CharacterName,
    [property: JsonPropertyName("profile_url")] string? ProfileUrl,
    [property: JsonPropertyName("total_clears")] int TotalClears,
    [property: JsonPropertyName("baseline_clears")] int? BaselineClears,
    [property: JsonPropertyName("commendations_total")] int CommendationsTotal,
    [property: JsonPropertyName("clears_by_category")] Dictionary<string, int> ClearsByCategory,
    [property: JsonPropertyName("recent_runs")] MentorRun[] RecentRuns,
    [property: JsonPropertyName("activity")] MentorActivity? Activity);

public sealed record MentorActivityDay(
    [property: JsonPropertyName("date")] DateOnly Date,
    [property: JsonPropertyName("runs")] int Runs);

public sealed record MentorActivity(
    [property: JsonPropertyName("days")] MentorActivityDay[] Days,
    [property: JsonPropertyName("current_streak")] int CurrentStreak,
    [property: JsonPropertyName("longest_streak")] int LongestStreak);

public sealed record AchievementInfo(
    [property: JsonPropertyName("id")] uint Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("points")] int Points,
    [property: JsonPropertyName("patch")] string Patch,
    [property: JsonPropertyName("category_id")] int CategoryId,
    [property: JsonPropertyName("tags")] string[]? Tags,
    [property: JsonPropertyName("related_ids")] uint[]? RelatedIds,
    [property: JsonPropertyName("guide_kind")] string? GuideKind,
    [property: JsonPropertyName("guide_name")] string? GuideName,
    [property: JsonPropertyName("guide_place")] string? GuidePlace,
    [property: JsonPropertyName("territory_id")] uint? TerritoryId,
    [property: JsonPropertyName("map_x")] float? MapX,
    [property: JsonPropertyName("map_y")] float? MapY);

public sealed record AchievementCategory(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name);

public sealed record AchievementType(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("categories")] AchievementCategory[] Categories);

public sealed record PluginAchievementsResponse(
    [property: JsonPropertyName("completed_ids")] uint[] CompletedIds,
    [property: JsonPropertyName("last_synced_at")] DateTimeOffset? LastSyncedAt);

public sealed record PluginAchievementsPayload(
    [property: JsonPropertyName("completed_ids")] uint[] CompletedIds);

public sealed record PluginAchievementsPushResponse(
    [property: JsonPropertyName("newly_completed_count")] int NewlyCompletedCount,
    [property: JsonPropertyName("unknown_ids")] uint[] UnknownIds,
    [property: JsonPropertyName("relic_stages_updated")] int RelicStagesUpdated);

public sealed record MsqQuest(
    [property: JsonPropertyName("id")] uint Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("expansion")] string Expansion,
    [property: JsonPropertyName("era_label")] string EraLabel,
    [property: JsonPropertyName("sort_order")] int SortOrder,
    [property: JsonPropertyName("level")] int? Level,
    [property: JsonPropertyName("patch")] string? Patch = null);

public sealed record PluginMsqResponse(
    [property: JsonPropertyName("current_quest_id")] uint? CurrentQuestId,
    [property: JsonPropertyName("last_synced_at")] DateTimeOffset? LastSyncedAt);

public sealed record PluginMsqPayload(
    [property: JsonPropertyName("completed_quest_ids")] uint[] CompletedQuestIds);

public sealed record PluginMsqPushResponse(
    [property: JsonPropertyName("current_quest_id")] uint? CurrentQuestId,
    [property: JsonPropertyName("advanced")] bool Advanced);

public sealed record PluginSettings(
    [property: JsonPropertyName("hide_spoilers")] bool HideSpoilers,
    [property: JsonPropertyName("profile")] Dictionary<string, bool> Profile,
    [property: JsonPropertyName("profile_url")] string? ProfileUrl);

/// <summary>Result of a read or push. `NotAvailable` means the website doesn't have the route yet (404).</summary>
public sealed record ApiResult<T>(T? Value, string? Error, bool NotAvailable = false)
{
    public bool Ok => Error == null && !NotAvailable;
}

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

    public Task<ApiResult<MountInfo[]>> GetMountsAsync() => SendAsync<MountInfo[]>(HttpMethod.Get, "mounts");

    public Task<ApiResult<PluginMountsResponse>> GetMountProgressAsync() =>
        SendAsync<PluginMountsResponse>(HttpMethod.Get, "plugin/mounts");

    public Task<ApiResult<PluginMountsPushResponse>> PushMountsAsync(uint[] collectedIds) =>
        SendAsync<PluginMountsPushResponse>(HttpMethod.Post, "plugin/mounts", new PluginMountsPayload(collectedIds));

    public Task<ApiResult<PluginFishResponse>> GetFishProgressAsync() =>
        SendAsync<PluginFishResponse>(HttpMethod.Get, "plugin/fish");

    public Task<ApiResult<FishingReference>> GetFishingReferenceAsync(JsonSerializerOptions options) =>
        GetCachedAsync<FishingReference>("fishing", "fishing.json", options);

    public Task<ApiResult<PluginFishPushResponse>> PushFishAsync(uint[] caughtIds) =>
        SendAsync<PluginFishPushResponse>(HttpMethod.Post, "plugin/fish", new PluginFishPayload(caughtIds));

    public Task<ApiResult<BeastExpansion[]>> GetBeastReferenceAsync() =>
        GetCachedAsync<BeastExpansion[]>("beastmaster/monsters", "beasts.json");

    public Task<ApiResult<PluginBeastmasterResponse>> GetBeastmasterProgressAsync() =>
        SendAsync<PluginBeastmasterResponse>(HttpMethod.Get, "plugin/beastmaster");

    public Task<ApiResult<PluginBeastmasterPushResponse>> PushBeastmasterAsync(uint[] capturedIds) =>
        SendAsync<PluginBeastmasterPushResponse>(HttpMethod.Post, "plugin/beastmaster", new PluginBeastmasterPayload(capturedIds));

    public Task<ApiResult<PluginBitesResponse>> PushBitesAsync(BiteReport[] bites) =>
        SendAsync<PluginBitesResponse>(HttpMethod.Post, "plugin/fish/bites", new PluginBitesPayload(bites));

    public Task<ApiResult<PluginMentorResponse>> GetMentorAsync() =>
        SendAsync<PluginMentorResponse>(HttpMethod.Get, "plugin/mentor");

    public Task<ApiResult<AchievementInfo[]>> GetAchievementsAsync() =>
        GetCachedAsync<AchievementInfo[]>("achievements", "achievements.json");

    public Task<ApiResult<AchievementType[]>> GetAchievementCategoriesAsync() =>
        GetCachedAsync<AchievementType[]>("achievement-categories", "achievement-categories.json");

    public Task<ApiResult<PluginAchievementsResponse>> GetAchievementProgressAsync() =>
        SendAsync<PluginAchievementsResponse>(HttpMethod.Get, "plugin/achievements");

    public Task<ApiResult<PluginAchievementsPushResponse>> PushAchievementsAsync(uint[] completedIds) =>
        SendAsync<PluginAchievementsPushResponse>(HttpMethod.Post, "plugin/achievements", new PluginAchievementsPayload(completedIds));

    public Task<ApiResult<RelicLine[]>> GetRelicLinesAsync() =>
        GetCachedAsync<RelicLine[]>("relics/lines", "relic-lines.json");

    public Task<ApiResult<RelicLineDetail>> GetRelicLineDetailAsync(int lineId) =>
        GetCachedAsync<RelicLineDetail>($"relics/lines/{lineId}/detail", $"relic-line-{lineId}.json");

    public Task<ApiResult<RelicProgress>> GetRelicProgressAsync() =>
        SendAsync<RelicProgress>(HttpMethod.Get, "plugin/relics");

    public Task<ApiResult<bool>> PutRelicItemAsync(int requirementId, int count) =>
        SendCommandAsync(HttpMethod.Put, $"plugin/relics/item/{requirementId}", new RelicCountPayload(count));

    public Task<ApiResult<bool>> PutRelicJobAsync(int lineId, string job, int stageOrder) =>
        SendCommandAsync(HttpMethod.Put, $"plugin/relics/job/{lineId}/{job}", new RelicJobPayload(stageOrder));

    public Task<ApiResult<MsqQuest[]>> GetMsqQuestsAsync() => GetCachedAsync<MsqQuest[]>("msq/quests", "msq-quests.json");

    public Task<ApiResult<PluginMsqResponse>> GetMsqProgressAsync() =>
        SendAsync<PluginMsqResponse>(HttpMethod.Get, "plugin/msq");

    public Task<ApiResult<PluginMsqPushResponse>> PushMsqAsync(uint[] completedQuestIds) =>
        SendAsync<PluginMsqPushResponse>(HttpMethod.Post, "plugin/msq", new PluginMsqPayload(completedQuestIds));

    public Task<ApiResult<PluginSettings>> GetSettingsAsync() =>
        SendAsync<PluginSettings>(HttpMethod.Get, "plugin/settings");

    /// <summary>Partial update: pass only the fields to change, e.g. <c>new { hide_spoilers = true }</c>.</summary>
    public Task<ApiResult<PluginSettings>> UpdateSettingsAsync(object partial) =>
        SendAsync<PluginSettings>(HttpMethod.Put, "plugin/settings", partial);

    /// <summary>GET with the body cached on disk and revalidated by ETag; the achievement list is about 1.2 MB.</summary>
    private async Task<ApiResult<T>> GetCachedAsync<T>(string relativePath, string fileName, JsonSerializerOptions? options = null)
    {
        var bodyPath = Path.Combine(Plugin.PluginInterface.ConfigDirectory.FullName, fileName);
        var etagPath = bodyPath + ".etag";
        try
        {
            using var request = BuildRequest(HttpMethod.Get, relativePath);
            if (File.Exists(bodyPath) && File.Exists(etagPath))
                request.Headers.TryAddWithoutValidation("If-None-Match", await File.ReadAllTextAsync(etagPath));
            using var response = await http.SendAsync(request);

            string json;
            if (response.StatusCode == System.Net.HttpStatusCode.NotModified)
            {
                json = await File.ReadAllTextAsync(bodyPath);
            }
            else if (response.IsSuccessStatusCode)
            {
                json = await response.Content.ReadAsStringAsync();
                await File.WriteAllTextAsync(bodyPath, json);
                if (response.Headers.ETag is { } etag)
                    await File.WriteAllTextAsync(etagPath, etag.ToString());
                else
                    File.Delete(etagPath);
            }
            else
            {
                return new ApiResult<T>(default, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            }
            return new ApiResult<T>(JsonSerializer.Deserialize<T>(json, options), null);
        }
        catch (Exception ex)
        {
            return new ApiResult<T>(default, ex.Message);
        }
    }

    // For endpoints that answer with an empty body.
    private async Task<ApiResult<bool>> SendCommandAsync(HttpMethod method, string relativePath, object body)
    {
        try
        {
            using var request = BuildRequest(method, relativePath);
            request.Content = JsonContent.Create(body);
            using var response = await http.SendAsync(request);
            return response.IsSuccessStatusCode
                ? new ApiResult<bool>(true, null)
                : new ApiResult<bool>(false, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }
        catch (Exception ex)
        {
            return new ApiResult<bool>(false, ex.Message);
        }
    }

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string relativePath, object? body = null)
    {
        try
        {
            using var request = BuildRequest(method, relativePath);
            if (body != null)
                request.Content = JsonContent.Create(body);
            using var response = await http.SendAsync(request);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return new ApiResult<T>(default, null, NotAvailable: true);
            if (!response.IsSuccessStatusCode)
                return new ApiResult<T>(default, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return new ApiResult<T>(await response.Content.ReadFromJsonAsync<T>(), null);
        }
        catch (Exception ex)
        {
            return new ApiResult<T>(default, ex.Message);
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

            Plugin.Log.Warning($"[EorzeanLedger] Run submission failed ({(int)response.StatusCode}), queueing for retry.");
            return false;
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "[EorzeanLedger] Run submission threw, queueing for retry.");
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
            Plugin.Log.Warning(ex, "[EorzeanLedger] Failed to load pending run queue.");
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
            Plugin.Log.Warning(ex, "[EorzeanLedger] Failed to persist pending run queue.");
        }
    }
}
