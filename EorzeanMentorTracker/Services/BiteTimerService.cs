using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace EorzeanMentorTracker.Services;

/// <summary>A bite measured from the line landing to the bite, waiting for the catch to name the fish.</summary>
public sealed record PendingBite(uint BaitId, int BiteMs, long At);

/// <summary>
/// Times each cast from the line landing in the water to the bite, then reports it once the catch
/// window names the fish. Bites that escape are dropped. Reports are batched to respect the server's rate limit.
/// </summary>
public sealed class BiteTimerService : IDisposable
{
    private const int MinBiteMs = 1000;
    private const int MaxBiteMs = 180_000;
    private const int BatchSize = 100;
    private const int MaxQueued = 500;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMinutes(10);
    private const long PendingTimeoutMs = 60_000;

    private readonly ApiClient apiClient;
    private readonly List<BiteReport> queue = [];
    private readonly Lock queueLock = new();
    private FishingState lastState;
    private long? castStartedAt;
    private uint castBait;
    private PendingBite? pending;
    private bool catchShown;
    private uint lastCaughtFish;
    private DateTime nextFlush = DateTime.UtcNow + FlushInterval;
    private int flushing;

    public string? LastBite { get; private set; }
    public int Sent { get; private set; }
    public string? Error { get; private set; }

    public int Queued
    {
        get { lock (queueLock) return queue.Count; }
    }

    public BiteTimerService(ApiClient apiClient)
    {
        this.apiClient = apiClient;
        Plugin.Framework.Update += OnUpdate;
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
    }

    public void Dispose()
    {
        Plugin.Framework.Update -= OnUpdate;
        Plugin.ClientState.TerritoryChanged -= OnTerritoryChanged;
        _ = FlushAsync();
    }

    private void OnTerritoryChanged(uint territory) => _ = FlushAsync();

    private unsafe void OnUpdate(IFramework framework)
    {
        if (!Plugin.ClientState.IsLoggedIn)
            return;
        var handler = EventFramework.Instance() == null ? null : EventFramework.Instance()->EventHandlerModule.FishingEventHandler;
        var state = handler == null ? FishingState.None : handler->State;
        var now = Environment.TickCount64;

        if (state == FishingState.LineInWater && lastState != FishingState.LineInWater)
        {
            castStartedAt = now;
            castBait = CurrentBait(handler);
            pending = null;
        }
        else if (state == FishingState.Bite && lastState == FishingState.LineInWater && castStartedAt is { } start)
        {
            pending = new PendingBite(castBait, (int)(now - start), now);
            castStartedAt = null;
        }
        else if (state != FishingState.LineInWater)
        {
            castStartedAt = null;
        }
        lastState = state;

        OnCatchWindow();
        if (pending != null && now - pending.At > PendingTimeoutMs)
            pending = null;
        if (DateTime.UtcNow >= nextFlush)
            _ = FlushAsync();
    }

    // The catch window opens once per landed fish; its item is the fish the pending bite belongs to.
    private unsafe void OnCatchWindow()
    {
        var agent = (AgentCatch*)AgentModule.Instance()->GetAgentByInternalId(AgentId.Catch);
        var shown = agent != null && agent->IsAgentActive();
        if (shown && !catchShown && agent->ItemId != 0)
        {
            var fish = agent->ItemId % 1_000_000;
            lastCaughtFish = fish;
            if (pending is { } bite)
                Record(fish, bite);
            pending = null;
        }
        catchShown = shown;
    }

    private void Record(uint fish, PendingBite bite)
    {
        var name = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>().GetRowOrDefault(fish)?.Name.ExtractText() ?? $"#{fish}";
        LastBite = $"{name}: {bite.BiteMs / 1000.0:0.0}s";
        if (!Plugin.Configuration.SharesBiteTimes() || bite.BaitId == 0 || bite.BiteMs is < MinBiteMs or > MaxBiteMs)
            return;
        lock (queueLock)
        {
            queue.Add(new BiteReport(fish, bite.BaitId, bite.BiteMs, null));
            if (queue.Count > MaxQueued)
                queue.RemoveAt(0);
        }
        if (Queued >= BatchSize)
            _ = FlushAsync();
    }

    private unsafe uint CurrentBait(FishingEventHandler* handler)
    {
        var flags = handler->CurrentCastBaitFlags;
        if (flags.HasFlag(FishingBaitFlags.Mooch))
            return lastCaughtFish;
        if (flags.HasFlag(FishingBaitFlags.Swimbait) && handler->CurrentSelectedSwimBait >= 0)
            return handler->SwimBaitItemIds[handler->CurrentSelectedSwimBait];
        return PlayerState.Instance()->FishingBait;
    }

    /// <summary>Sends queued reports. Failed batches stay queued for the next flush.</summary>
    public async Task FlushAsync()
    {
        nextFlush = DateTime.UtcNow + FlushInterval;
        if (string.IsNullOrEmpty(Plugin.Configuration.PluginToken) || Interlocked.Exchange(ref flushing, 1) == 1)
            return;
        try
        {
            BiteReport[] batch;
            lock (queueLock)
                batch = queue.Take(BatchSize).ToArray();
            if (batch.Length == 0)
                return;
            var result = await apiClient.PushBitesAsync(batch);
            if (!result.Ok)
            {
                Error = result.NotAvailable ? "The website doesn't accept bite times yet." : result.Error;
                return;
            }
            Error = null;
            Sent += batch.Length;
            lock (queueLock)
                queue.RemoveRange(0, Math.Min(batch.Length, queue.Count));
        }
        finally
        {
            Volatile.Write(ref flushing, 0);
        }
    }
}
