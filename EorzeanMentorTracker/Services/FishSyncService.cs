using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace EorzeanMentorTracker.Services;

/// <summary>Reads the fish and spearfish log from the client and pushes the caught Item ids. Pushes are additive server-side.</summary>
public sealed class FishSyncService : IDisposable
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(10);

    private readonly ApiClient apiClient;
    private int busy;
    private uint[] lastPushed = [];
    private (uint Fish, uint Spearfish) lastCounts;
    private DateTime nextCheck;

    public HashSet<uint> CaughtIds { get; private set; } = [];
    public int CaughtFish { get; private set; }
    public int TotalFish { get; private set; }
    public int CaughtSpearfish { get; private set; }
    public int TotalSpearfish { get; private set; }
    public DateTimeOffset? LastSyncedAt { get; private set; }
    public string Status { get; private set; } = "Not synced yet.";
    public bool IsBusy => busy != 0;

    public FishSyncService(ApiClient apiClient)
    {
        this.apiClient = apiClient;
        Plugin.ClientState.Login += OnAutoTrigger;
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
        Plugin.Framework.Update += OnUpdate;
        if (!string.IsNullOrEmpty(Plugin.Configuration.PluginToken))
            _ = LoadLastSyncedAsync();
        if (Plugin.ClientState.IsLoggedIn)
            OnAutoTrigger();
    }

    private async Task LoadLastSyncedAsync()
    {
        var progress = await apiClient.GetFishProgressAsync();
        if (progress.Ok && progress.Value != null)
            LastSyncedAt ??= progress.Value.LastSyncedAt;
    }

    public void Dispose()
    {
        Plugin.ClientState.Login -= OnAutoTrigger;
        Plugin.ClientState.TerritoryChanged -= OnTerritoryChanged;
        Plugin.Framework.Update -= OnUpdate;
    }

    private void OnTerritoryChanged(uint _) => OnAutoTrigger();

    private void OnAutoTrigger()
    {
        if (Plugin.Configuration.AutoSyncFish && !string.IsNullOrEmpty(Plugin.Configuration.PluginToken))
            _ = SyncAsync(force: false);
    }

    // A new log entry bumps the client's caught counters; sync then instead of waiting for a zone change.
    private unsafe void OnUpdate(Dalamud.Plugin.Services.IFramework framework)
    {
        if (DateTime.UtcNow < nextCheck || !Plugin.ClientState.IsLoggedIn)
            return;
        nextCheck = DateTime.UtcNow + CheckInterval;
        var state = PlayerState.Instance();
        var counts = (state->NumFishCaught, state->NumSpearfishCaught);
        if (counts == lastCounts)
            return;
        var first = lastCounts == default;
        lastCounts = counts;
        if (!first)
            OnAutoTrigger();
    }

    /// <summary>Pushes the caught set if it changed since the last push (or always when forced).</summary>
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

            var caught = await Plugin.Framework.RunOnFrameworkThread(ReadCaught);
            if (!force && caught.SequenceEqual(lastPushed))
                return;

            var push = await apiClient.PushFishAsync(caught);
            if (push.NotAvailable)
            {
                Status = "The website doesn't support fish sync yet.";
                return;
            }
            if (!push.Ok || push.Value == null)
            {
                Status = $"Sync failed: {push.Error}";
                return;
            }
            lastPushed = caught;
            LastSyncedAt = DateTimeOffset.Now;
            Status = push.Value.NewlyCaughtCount > 0
                ? $"Synced: {push.Value.NewlyCaughtCount} new fish added."
                : "Synced: nothing new.";
        }
        finally
        {
            Volatile.Write(ref busy, 0);
        }
    }

    private unsafe uint[] ReadCaught()
    {
        var state = PlayerState.Instance();
        var fish = Plugin.DataManager.GetExcelSheet<FishParameter>()
            .Where(row => row.IsInLog && row.Item.RowId != 0)
            .ToArray();
        var spearfish = Plugin.DataManager.GetExcelSheet<SpearfishingItem>()
            .Where(row => row.RowId is > 20000 and < 30000 && row.Item.RowId != 0)
            .ToArray();
        var caughtFish = fish.Where(row => state->IsFishCaught(row.RowId)).Select(row => row.Item.RowId).ToArray();
        var caughtSpearfish = spearfish.Where(row => state->IsSpearfishCaught(row.RowId)).Select(row => row.Item.RowId).ToArray();

        TotalFish = fish.Length;
        CaughtFish = caughtFish.Length;
        TotalSpearfish = spearfish.Length;
        CaughtSpearfish = caughtSpearfish.Length;
        var caught = caughtFish.Concat(caughtSpearfish).Distinct().Order().ToArray();
        CaughtIds = [.. caught];
        return caught;
    }
}
