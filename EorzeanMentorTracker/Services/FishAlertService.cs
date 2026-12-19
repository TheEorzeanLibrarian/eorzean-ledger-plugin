using System;
using System.Collections.Generic;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace EorzeanMentorTracker.Services;

/// <summary>
/// Per-fish alerts a set number of real minutes before a window opens, like the website's "Notify me":
/// a chat line with a map link, a chat sound and a toast. Alerts are kept in the plugin config.
/// </summary>
public sealed class FishAlertService : IDisposable
{
    public static readonly int[] Presets = [10, 5, 3, 1];
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    private readonly FishingService fishing;
    private readonly Dictionary<int, long> firedFor = [];
    private DateTime nextCheck;

    public FishAlertService(FishingService fishing)
    {
        this.fishing = fishing;
        Plugin.Framework.Update += OnUpdate;
    }

    public void Dispose() => Plugin.Framework.Update -= OnUpdate;

    public static int? LeadMinutes(int fishId) =>
        Plugin.Configuration.FishAlerts.TryGetValue(fishId, out var minutes) ? minutes : null;

    public static void Set(int fishId, int? minutes)
    {
        if (minutes is { } m)
            Plugin.Configuration.FishAlerts[fishId] = m;
        else
            Plugin.Configuration.FishAlerts.Remove(fishId);
        Plugin.Configuration.Save();
    }

    private void OnUpdate(IFramework framework)
    {
        if (DateTime.UtcNow < nextCheck || Plugin.Configuration.FishAlerts.Count == 0)
            return;
        nextCheck = DateTime.UtcNow + CheckInterval;
        fishing.EnsureLoaded();
        if (fishing.Reference == null)
            return;

        var now = Eorzea.NowMs;
        foreach (var (fishId, minutes) in Plugin.Configuration.FishAlerts)
        {
            if (!fishing.Fish.TryGetValue(fishId, out var fish) || fishing.Windows(fish, now, 1) is not [var next])
                continue;
            if (next.Start - now > minutes * 60_000L || firedFor.GetValueOrDefault(fishId) == next.Start)
                continue;
            firedFor[fishId] = next.Start;
            Fire(fish, next, now);
        }
    }

    public void Test(FishInfo fish)
    {
        var now = Eorzea.NowMs;
        Fire(fish, fishing.Windows(fish, now, 1) is [var next] ? next : new FishWindow(now, now), now);
    }

    private void Fire(FishInfo fish, FishWindow window, long now)
    {
        var text = window.Start <= now
            ? $"{fish.Name} is open now ({Eorzea.FormatCountdown(window.End - now)} left)."
            : $"{fish.Name} opens in {Eorzea.FormatCountdown(window.Start - now)}.";
        var message = new SeStringBuilder().AddUiForeground("[Eorzean Ledger] ", 500).AddText(text + " ");
        if (fish.SpotIds.Length > 0 && fishing.Spots.TryGetValue(fish.SpotIds[0], out var spot) && fishing.CanFlag(spot)
            && Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(spot.TerritoryId!.Value) is { } territory && territory.Map.RowId != 0)
            message.Append(SeString.CreateMapLink(spot.TerritoryId.Value, territory.Map.RowId, spot.MapX!.Value, spot.MapY!.Value, 0.05f));
        Plugin.ChatGui.Print(message.Build());
        Plugin.ToastGui.ShowNormal(text);
        PlaySound();
    }

    private static unsafe void PlaySound() => FFXIVClientStructs.FFXIV.Client.UI.UIGlobals.PlayChatSoundEffect(6);
}
