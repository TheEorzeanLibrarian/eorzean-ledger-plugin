using System;
using System.Threading.Tasks;
using Dalamud.Game.DutyState;
using Lumina.Excel.Sheets;

namespace EorzeanMentorTracker.Services;

/// <summary>
/// State machine for a single Mentor Roulette run: detects roulette entry, times the run, and
/// decides Cleared vs Disbanded. See RouletteResolver for the underlying game-data facts.
///
/// - Roulette membership is decided once, at duty start, from the queue info captured at CfPop,
///   not the player's Mentor online status (which would also match duties queued directly).
/// - Duration is this client's own wall-clock time, which sidesteps parsing localized clear-time
///   chat text.
/// - DutyCompleted firing first means Cleared; the territory changing before that means
///   Disbanded, which covers both a vote-to-disband and the mentor bailing early.
/// </summary>
public sealed class DutyTrackingService : IDisposable
{
    private readonly ApiClient apiClient;
    private readonly CommendationTracker commendationTracker;

    private byte pendingRouletteId;
    private bool isTrackingRun;
    private ContentFinderCondition? currentDuty;
    private uint currentJobId;
    private DateTime startTimeUtc;

    public string CurrentStatus { get; private set; } = "Idle";

    /// <summary>True while a Mentor Roulette run is actively being timed.</summary>
    public bool IsTracking => isTrackingRun;

    public string? CurrentDutyName => currentDuty.HasValue ? RouletteResolver.ResolveDutyName(currentDuty.Value) : null;

    public string? CurrentCategory => currentDuty.HasValue ? RouletteResolver.ResolveCategory(currentDuty.Value) : null;

    public string? CurrentJob => currentJobId == 0 ? null : RouletteResolver.ResolveJobAbbreviation(currentJobId);

    /// <summary>Live elapsed time for the run in progress; 0 when not tracking.</summary>
    public int CurrentDurationSeconds => isTrackingRun ? (int)(DateTime.UtcNow - startTimeUtc).TotalSeconds : 0;

    public DutyTrackingService(ApiClient apiClient, CommendationTracker commendationTracker)
    {
        this.apiClient = apiClient;
        this.commendationTracker = commendationTracker;

        Plugin.ClientState.CfPop += OnCfPop;
        Plugin.DutyState.DutyStarted += OnDutyStarted;
        Plugin.DutyState.DutyCompleted += OnDutyCompleted;
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
    }

    public void Dispose()
    {
        Plugin.ClientState.CfPop -= OnCfPop;
        Plugin.DutyState.DutyStarted -= OnDutyStarted;
        Plugin.DutyState.DutyCompleted -= OnDutyCompleted;
        Plugin.ClientState.TerritoryChanged -= OnTerritoryChanged;
    }

    private void OnCfPop(ContentFinderCondition condition)
    {
        // Stash it here since the ContentsFinder queue info may already be cleared by the time
        // DutyStarted fires (after loading in).
        if (RouletteResolver.TryGetQueuedRouletteId(out var rouletteId))
            pendingRouletteId = rouletteId;
    }

    private void OnDutyStarted(IDutyStateEventArgs args)
    {
        var rouletteId = pendingRouletteId;
        pendingRouletteId = 0;

        if (rouletteId == 0)
            RouletteResolver.TryGetQueuedRouletteId(out rouletteId);

        var isMentorRoulette = RouletteResolver.IsQueuedRouletteMentor(rouletteId);
        if (!isMentorRoulette && Plugin.Configuration.DevModeTrackAnyDuty)
        {
            Plugin.Log.Warning(
                "[EorzeanMentorTracker] DEV MODE: tracking a non-Mentor-Roulette duty for testing purposes.");
            isMentorRoulette = true;
        }

        if (!Plugin.Configuration.EnableTracking || !isMentorRoulette)
        {
            isTrackingRun = false;
            currentDuty = null;
            CurrentStatus = "Idle (not Mentor Roulette)";
            return;
        }

        var duty = args.ContentFinderCondition.ValueNullable;
        if (duty == null)
        {
            isTrackingRun = false;
            CurrentStatus = "Idle (unresolved duty)";
            return;
        }

        currentDuty = duty;
        currentJobId = Plugin.ObjectTable.LocalPlayer?.ClassJob.RowId ?? 0;
        startTimeUtc = DateTime.UtcNow;
        commendationTracker.Reset();
        isTrackingRun = true;
        CurrentStatus = "Tracking";
        Plugin.Log.Information($"[EorzeanMentorTracker] Mentor Roulette duty started: {duty.Value.Name}");
    }

    private void OnDutyCompleted(IDutyStateEventArgs args)
    {
        if (!isTrackingRun || currentDuty == null)
            return;

        FinishRun("Cleared");
    }

    private void OnTerritoryChanged(uint territoryType)
    {
        if (!isTrackingRun || currentDuty == null)
            return;

        // Left the instance without DutyCompleted having fired first.
        FinishRun("Disbanded");
    }

    private void FinishRun(string status)
    {
        var duty = currentDuty!.Value;
        var jobId = currentJobId;
        var elapsed = DateTime.UtcNow - startTimeUtc;
        var elapsedMinutes = (int)elapsed.TotalMinutes;
        var elapsedSeconds = elapsed.Seconds;

        isTrackingRun = false;
        currentDuty = null;
        currentJobId = 0;
        CurrentStatus = "Idle";

        var dutyName = RouletteResolver.ResolveDutyName(duty);
        var category = RouletteResolver.ResolveCategory(duty);
        var job = RouletteResolver.ResolveJobAbbreviation(jobId);

        Plugin.Log.Information(
            $"[EorzeanMentorTracker] Duty finished '{dutyName}' job={job} status={status} minutes={elapsedMinutes} seconds={elapsedSeconds}");

        // There's no fixed timer on the commendation prompt, so a slow party member's
        // commendation can land after we've left. 60s catches most of them without holding
        // up submission too long.
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(60));
            var commendations = commendationTracker.ReadAndReset();
            await apiClient.SubmitRunAsync(new PluginRunPayload(dutyName, category, job, elapsedMinutes, elapsedSeconds, status, commendations));
        });
    }
}
