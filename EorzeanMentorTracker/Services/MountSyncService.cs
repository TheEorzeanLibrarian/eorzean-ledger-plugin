using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Mount = Lumina.Excel.Sheets.Mount;

namespace EorzeanMentorTracker.Services;

/// <summary>Reads unlocked mounts from the client and pushes them to the website. Pushes are additive server-side.</summary>
public sealed class MountSyncService : IDisposable
{
    private readonly ApiClient apiClient;
    private int busy;
    private uint[] lastPushed = [];

    public MountInfo[] Mounts { get; private set; } = [];
    public HashSet<uint> CollectedIds { get; private set; } = [];
    public DateTimeOffset? LastSyncedAt { get; private set; }
    public string Status { get; private set; } = "Not synced yet.";
    public bool NotAvailable { get; private set; }
    public bool IsBusy => busy != 0;

    public MountSyncService(ApiClient apiClient)
    {
        this.apiClient = apiClient;
        Plugin.ClientState.Login += OnAutoTrigger;
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
        // Installed or reloaded mid-session: no Login event will fire.
        if (Plugin.ClientState.IsLoggedIn)
            OnAutoTrigger();
    }

    public void Dispose()
    {
        Plugin.ClientState.Login -= OnAutoTrigger;
        Plugin.ClientState.TerritoryChanged -= OnTerritoryChanged;
    }

    private void OnTerritoryChanged(uint _) => OnAutoTrigger();

    private void OnAutoTrigger()
    {
        if (Plugin.Configuration.AutoSyncMounts && !string.IsNullOrEmpty(Plugin.Configuration.PluginToken))
            _ = SyncAsync(force: false);
    }

    /// <summary>Pushes the unlocked set if it changed since the last push (or always when forced), then reloads progress.</summary>
    public async Task SyncAsync(bool force)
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

            var unlocked = await Plugin.Framework.RunOnFrameworkThread(ReadUnlockedMounts);
            var changed = force || !unlocked.SequenceEqual(lastPushed);
            if (!changed && Mounts.Length > 0)
                return;
            if (changed)
            {
                var push = await apiClient.PushMountsAsync(unlocked);
                if (!HandleResult(push))
                    return;
                lastPushed = unlocked;
                Status = push.Value!.NewlyCollectedCount > 0
                    ? $"Synced: {push.Value.NewlyCollectedCount} new mount(s) added."
                    : "Synced: nothing new.";
            }

            await RefreshCoreAsync();
        }
        finally
        {
            Volatile.Write(ref busy, 0);
        }
    }

    /// <summary>Reloads the mount list and the website's progress without pushing.</summary>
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
        if (Mounts.Length == 0)
        {
            var list = await apiClient.GetMountsAsync();
            if (!HandleResult(list))
                return;
            Mounts = list.Value!;
        }

        var progress = await apiClient.GetMountProgressAsync();
        if (!HandleResult(progress))
            return;
        CollectedIds = [.. progress.Value!.CollectedIds];
        LastSyncedAt = progress.Value.LastSyncedAt;
    }

    private bool HandleResult<T>(ApiResult<T> result)
    {
        NotAvailable = result.NotAvailable;
        if (result.NotAvailable)
            Status = "The website doesn't support mount sync yet.";
        else if (result.Error != null)
            Status = $"Sync failed: {result.Error}";
        return result.Ok && result.Value != null;
    }

    private static unsafe uint[] ReadUnlockedMounts()
    {
        var state = PlayerState.Instance();
        return Plugin.DataManager.GetExcelSheet<Mount>()
            .Where(row => row.RowId != 0 && state->IsMountUnlocked(row.RowId))
            .Select(row => row.RowId)
            .Order()
            .ToArray();
    }
}
