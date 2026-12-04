using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace EorzeanMentorTracker.Services;

/// <summary>Reads completed main scenario quests from the client and pushes them; the website keeps the furthest one.</summary>
public sealed class MsqSyncService : IDisposable
{
    private readonly ApiClient apiClient;
    private int busy;
    private uint[] lastPushed = [];

    public MsqQuest[] Quests { get; private set; } = [];
    /// <summary>Completed quests as the game reports them; empty until the first read.</summary>
    public HashSet<uint> CompletedIds { get; private set; } = [];
    public uint? CurrentQuestId { get; private set; }
    public DateTimeOffset? LastSyncedAt { get; private set; }
    public string Status { get; private set; } = "Not synced yet.";
    public bool NotAvailable { get; private set; }
    public bool IsBusy => busy != 0;

    /// <summary>Patch of the furthest completed MSQ quest, from the game when read, else the website. Null if unknown.</summary>
    public decimal? FurthestPatch
    {
        get
        {
            var done = CompletedIds;
            var furthest = done.Count > 0
                ? Quests.LastOrDefault(q => done.Contains(q.Id))
                : Quests.FirstOrDefault(q => q.Id == CurrentQuestId);
            return ParsePatch(furthest?.Patch);
        }
    }

    /// <summary>"6.55" -> 6.55; patches compare as decimals (6.45 &lt; 6.5 &lt; 6.55).</summary>
    public static decimal? ParsePatch(string? patch) =>
        decimal.TryParse(patch, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    public MsqSyncService(ApiClient apiClient)
    {
        this.apiClient = apiClient;
        Plugin.ClientState.Login += OnAutoTrigger;
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
        if (Plugin.ClientState.IsLoggedIn)
            OnAutoTrigger();
    }

    public void Dispose()
    {
        Plugin.ClientState.Login -= OnAutoTrigger;
        Plugin.ClientState.TerritoryChanged -= OnTerritoryChanged;
    }

    private void OnTerritoryChanged(uint territory) => OnAutoTrigger();

    private void OnAutoTrigger()
    {
        if (Plugin.Configuration.AutoSyncMsq && !string.IsNullOrEmpty(Plugin.Configuration.PluginToken))
            _ = SyncAsync(force: false);
    }

    public async Task SyncAsync(bool force)
    {
        if (Interlocked.Exchange(ref busy, 1) == 1)
            return;
        try
        {
            if (!await LoadQuestsAsync())
                return;
            if (!Plugin.ClientState.IsLoggedIn)
            {
                Status = "Log in to a character to sync.";
                return;
            }

            var ids = Quests.Select(q => q.Id).ToArray();
            var completed = await Plugin.Framework.RunOnFrameworkThread(() => ReadCompleted(ids));
            CompletedIds = [.. completed];
            if (!force && completed.SequenceEqual(lastPushed))
                return;

            var push = await apiClient.PushMsqAsync(completed);
            if (!HandleResult(push))
                return;
            lastPushed = completed;
            CurrentQuestId = push.Value!.CurrentQuestId;
            LastSyncedAt = DateTimeOffset.Now;
            Status = push.Value.Advanced ? "Synced: Scenario Ledger moved forward." : "Synced: nothing new.";
        }
        finally
        {
            Volatile.Write(ref busy, 0);
        }
    }

    public async Task RefreshAsync()
    {
        if (Interlocked.Exchange(ref busy, 1) == 1)
            return;
        try
        {
            if (!await LoadQuestsAsync())
                return;
            var progress = await apiClient.GetMsqProgressAsync();
            if (!HandleResult(progress))
                return;
            CurrentQuestId = progress.Value!.CurrentQuestId;
            LastSyncedAt = progress.Value.LastSyncedAt;
        }
        finally
        {
            Volatile.Write(ref busy, 0);
        }
    }

    private async Task<bool> LoadQuestsAsync()
    {
        if (Quests.Length > 0)
            return true;
        var list = await apiClient.GetMsqQuestsAsync();
        if (!HandleResult(list))
            return false;
        Quests = list.Value!;
        return true;
    }

    private bool HandleResult<T>(ApiResult<T> result)
    {
        NotAvailable = result.NotAvailable;
        if (result.NotAvailable)
            Status = "The website doesn't support Scenario Ledger sync yet.";
        else if (result.Error != null)
            Status = $"Sync failed: {result.Error}";
        return result.Ok && result.Value != null;
    }

    private static uint[] ReadCompleted(uint[] questIds) =>
        questIds.Where(QuestManager.IsQuestComplete).Order().ToArray();
}
