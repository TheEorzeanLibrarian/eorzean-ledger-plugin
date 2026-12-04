using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Achievement = FFXIVClientStructs.FFXIV.Client.Game.UI.Achievement;
using AchievementSheet = Lumina.Excel.Sheets.Achievement;

namespace EorzeanMentorTracker.Services;

/// <summary>
/// Loads completed achievements from the game server without opening the Achievements window
/// (RequestCompletedAchievements), then pushes them. The website derives relic stages and MSQ
/// checkpoints from the pushed set.
/// </summary>
public sealed class AchievementSyncService : IDisposable
{
    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(20);

    private readonly ApiClient apiClient;
    private int busy;
    private uint[] lastPushed = [];

    public AchievementInfo[] Achievements { get; private set; } = [];
    public AchievementType[] Types { get; private set; } = [];
    public HashSet<uint> CompletedIds { get; private set; } = [];
    public DateTimeOffset? LastSyncedAt { get; private set; }
    public string Status { get; private set; } = "Not synced yet.";
    public bool NotAvailable { get; private set; }
    public bool IsBusy => busy != 0;

    public AchievementSyncService(ApiClient apiClient)
    {
        this.apiClient = apiClient;
        Plugin.ClientState.Login += OnLogin;
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
        if (Plugin.ClientState.IsLoggedIn)
            OnLogin();
    }

    public void Dispose()
    {
        Plugin.ClientState.Login -= OnLogin;
        Plugin.ClientState.TerritoryChanged -= OnTerritoryChanged;
    }

    private static bool CanAutoSync =>
        Plugin.Configuration.LoadAchievementsOnLogin && !string.IsNullOrEmpty(Plugin.Configuration.PluginToken);

    private void OnLogin()
    {
        if (CanAutoSync)
            _ = SyncAsync(force: false, requestLoad: true);
    }

    // Catches achievements earned mid-session; only reads data the game already has.
    private void OnTerritoryChanged(uint territory)
    {
        if (CanAutoSync)
            _ = SyncAsync(force: false, requestLoad: false);
    }

    public async Task SyncAsync(bool force, bool requestLoad = true)
    {
        if (Interlocked.Exchange(ref busy, 1) == 1)
            return;
        try
        {
            if (!Plugin.ClientState.IsLoggedIn)
            {
                Status = "Log in to a character to sync.";
                return;
            }

            if (!await EnsureLoadedAsync(requestLoad))
            {
                if (requestLoad)
                    Status = "The game didn't send achievement data. Open the Achievements window once, then press Sync now.";
                return;
            }

            var completed = await Plugin.Framework.RunOnFrameworkThread(ReadCompleted);
            var changed = force || !completed.SequenceEqual(lastPushed);
            if (!changed && Achievements.Length > 0)
                return;
            if (changed)
            {
                var push = await apiClient.PushAchievementsAsync(completed);
                if (!HandleResult(push))
                    return;
                lastPushed = completed;
                var p = push.Value!;
                Status = p.NewlyCompletedCount > 0
                    ? $"Synced: {p.NewlyCompletedCount} new achievement(s)" + (p.RelicStagesUpdated > 0 ? $", {p.RelicStagesUpdated} relic step(s) updated." : ".")
                    : "Synced: nothing new.";
            }

            await RefreshCoreAsync();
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
            await RefreshCoreAsync();
        }
        finally
        {
            Volatile.Write(ref busy, 0);
        }
    }

    private async Task RefreshCoreAsync()
    {
        if (Achievements.Length == 0)
        {
            var list = await apiClient.GetAchievementsAsync();
            var types = await apiClient.GetAchievementCategoriesAsync();
            if (!HandleResult(list) || !HandleResult(types))
                return;
            Achievements = list.Value!;
            Types = types.Value!;
        }

        var progress = await apiClient.GetAchievementProgressAsync();
        if (!HandleResult(progress))
            return;
        CompletedIds = [.. progress.Value!.CompletedIds];
        LastSyncedAt = progress.Value.LastSyncedAt;
    }

    private static async Task<bool> EnsureLoadedAsync(bool requestLoad)
    {
        if (await Plugin.Framework.RunOnFrameworkThread(IsLoaded))
            return true;
        if (!requestLoad)
            return false;

        await Plugin.Framework.RunOnFrameworkThread(RequestLoad);
        var deadline = DateTime.UtcNow + LoadTimeout;
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(500);
            if (await Plugin.Framework.RunOnFrameworkThread(IsLoaded))
                return true;
        }
        return false;
    }

    private bool HandleResult<T>(ApiResult<T> result)
    {
        NotAvailable = result.NotAvailable;
        if (result.NotAvailable)
            Status = "The website doesn't support achievement sync yet.";
        else if (result.Error != null)
            Status = $"Sync failed: {result.Error}";
        return result.Ok && result.Value != null;
    }

    private static unsafe bool IsLoaded() => Achievement.Instance()->IsLoaded();

    private static unsafe void RequestLoad() => Achievement.Instance()->RequestCompletedAchievements();

    private static unsafe uint[] ReadCompleted()
    {
        var state = Achievement.Instance();
        return Plugin.DataManager.GetExcelSheet<AchievementSheet>()
            .Where(row => row.RowId != 0 && state->IsComplete((int)row.RowId))
            .Select(row => row.RowId)
            .Order()
            .ToArray();
    }
}
