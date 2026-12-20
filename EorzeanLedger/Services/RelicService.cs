using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace EorzeanLedger.Services;

public sealed record RelicLineStage(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("item_level")] int? ItemLevel);

public sealed record RelicLine(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("expansion")] string Expansion,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("has_data")] bool HasData,
    [property: JsonPropertyName("job_count")] int JobCount,
    [property: JsonPropertyName("stages")] RelicLineStage[] Stages);

public sealed record RelicRequirement(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("note")] string? Note,
    [property: JsonPropertyName("per_relic_count")] int PerRelicCount,
    [property: JsonPropertyName("scales_with_jobs")] bool ScalesWithJobs,
    [property: JsonPropertyName("garland_tools_id")] uint? ItemId,
    [property: JsonPropertyName("wiki_url")] string? WikiUrl,
    [property: JsonPropertyName("currency_name")] string? CurrencyName,
    [property: JsonPropertyName("currency_cost")] int? CurrencyCost);

public sealed record RelicStage(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("stage_order")] int StageOrder,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("item_level")] int? ItemLevel,
    [property: JsonPropertyName("is_optional")] bool IsOptional,
    [property: JsonPropertyName("requirements")] RelicRequirement[] Requirements,
    [property: JsonPropertyName("guide_npc")] string? GuideNpc,
    [property: JsonPropertyName("guide_place")] string? GuidePlace,
    [property: JsonPropertyName("territory_id")] uint? TerritoryId,
    [property: JsonPropertyName("map_x")] float? MapX,
    [property: JsonPropertyName("map_y")] float? MapY);

public sealed record RelicWeapon(
    [property: JsonPropertyName("relic_stage_id")] int StageId,
    [property: JsonPropertyName("job_code")] string JobCode,
    [property: JsonPropertyName("item_id")] uint ItemId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("item_level")] int ItemLevel);

public sealed record RelicLineDetail(
    [property: JsonPropertyName("stages")] RelicStage[] Stages,
    [property: JsonPropertyName("weapons")] RelicWeapon[] Weapons);

public sealed record RelicProgress(
    [property: JsonPropertyName("item_progress")] Dictionary<int, int> ItemProgress,
    [property: JsonPropertyName("job_progress")] Dictionary<int, Dictionary<string, int>> JobProgress);

public sealed record RelicCountPayload([property: JsonPropertyName("current_count")] int CurrentCount);

public sealed record RelicJobPayload([property: JsonPropertyName("furthest_stage_order")] int FurthestStageOrder);

/// <summary>Relic lines, their stages and the linked character's progress; edits save straight to the website.</summary>
public sealed class RelicService(ApiClient apiClient)
{
    private readonly Dictionary<int, RelicLineDetail> details = [];
    private readonly HashSet<int> loadingDetails = [];
    private bool loading;

    public RelicLine[] Lines { get; private set; } = [];
    public RelicProgress Progress { get; private set; } = new([], []);
    public string? Error { get; private set; }
    /// <summary>The website predates the plugin relic API, so progress can't be read yet.</summary>
    public bool NotAvailable { get; private set; }

    public RelicLineDetail? Detail(int lineId)
    {
        if (details.TryGetValue(lineId, out var detail))
            return detail;
        if (loadingDetails.Add(lineId))
            _ = LoadDetailAsync(lineId);
        return null;
    }

    public async Task LoadAsync()
    {
        if (loading || Lines.Length > 0)
            return;
        loading = true;
        var lines = await apiClient.GetRelicLinesAsync();
        Lines = lines.Value ?? [];
        Error = lines.Error;
        await ReloadProgressAsync();
        Error ??= lines.Error;
        loading = false;
    }

    public async Task ReloadProgressAsync()
    {
        var progress = await apiClient.GetRelicProgressAsync();
        if (progress.Value is { } value)
            Progress = value;
        NotAvailable = progress.NotAvailable;
        Error = progress.Error;
    }

    private async Task LoadDetailAsync(int lineId)
    {
        var result = await apiClient.GetRelicLineDetailAsync(lineId);
        if (result.Value is { } detail)
            details[lineId] = detail;
        else
            Error = result.Error;
        loadingDetails.Remove(lineId);
    }

    /// <summary>Finished relic weapons (job reached the line's last non-optional stage) and all weapons, over lines loaded so far.</summary>
    public (int Done, int Total) WeaponTotals()
    {
        var (done, total) = (0, 0);
        foreach (var line in Lines.Where(l => l.HasData))
        {
            total += line.JobCount;
            if (Detail(line.Id)?.Stages.LastOrDefault(s => !s.IsOptional) is not { } last)
                continue;
            done += Progress.JobProgress.GetValueOrDefault(line.Id)?.Values.Count(order => order >= last.StageOrder) ?? 0;
        }
        return (done, total);
    }

    public int Count(int requirementId) => Progress.ItemProgress.GetValueOrDefault(requirementId);

    public static int Target(RelicRequirement r, int jobCount) => r.ScalesWithJobs ? r.PerRelicCount * jobCount : r.PerRelicCount;

    public bool StageComplete(RelicStage stage, int jobCount) =>
        stage.Requirements.Length > 0 && stage.Requirements.All(r => Count(r.Id) >= Target(r, jobCount));

    public int JobStage(int lineId, string job) =>
        Progress.JobProgress.GetValueOrDefault(lineId)?.GetValueOrDefault(job) ?? 0;

    public async Task SetCountAsync(int requirementId, int count)
    {
        Progress.ItemProgress[requirementId] = count;
        var result = await apiClient.PutRelicItemAsync(requirementId, count);
        Error = result.Error;
    }

    public async Task SetJobStageAsync(int lineId, string job, int stageOrder)
    {
        if (!Progress.JobProgress.TryGetValue(lineId, out var jobs))
            Progress.JobProgress[lineId] = jobs = [];
        if (stageOrder <= 0)
            jobs.Remove(job);
        else
            jobs[job] = stageOrder;
        var result = await apiClient.PutRelicJobAsync(lineId, job, stageOrder);
        Error = result.Error;
    }
}
