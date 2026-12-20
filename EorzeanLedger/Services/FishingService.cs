using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Lumina.Excel.Sheets;

namespace EorzeanLedger.Services;

public sealed record FishConditions
{
    public double? StartHour { get; init; }
    public double? EndHour { get; init; }
    public int[]? Weather { get; init; }
    public int[]? PreviousWeather { get; init; }
    public int[] BaitChain { get; init; } = [];
    public int[]? AltBaits { get; init; }
    public int[][] Predators { get; init; } = [];
    public int? IntuitionSeconds { get; init; }
    public string? Hookset { get; init; }
    public string? Tug { get; init; }
    public string? Lure { get; init; }
    public string? Gig { get; init; }
    public Dictionary<string, string?>? Folklore { get; init; }
    public bool? FishEyes { get; init; }
    public bool? Snagging { get; init; }
    public bool? Collectable { get; init; }
    public bool? Spectral { get; init; }
    public string[]? OceanTimes { get; init; }
    public int? Points { get; init; }
}

public sealed record FishInfo
{
    public int Id { get; init; }
    public string Kind { get; init; } = "fish";
    public string Name { get; init; } = "";
    public uint Icon { get; init; }
    public string Patch { get; init; } = "";
    public bool BigFish { get; init; }
    public int[] SpotIds { get; init; } = [];
    public string? Description { get; init; }
    public FishConditions Conditions { get; init; } = new();
}

public sealed record FishingSpotInfo
{
    public int Id { get; init; }
    public string Kind { get; init; } = "fishing";
    public string Name { get; init; } = "";
    public int? ZoneId { get; init; }
    public uint? TerritoryId { get; init; }
    public float? MapX { get; init; }
    public float? MapY { get; init; }
}

public sealed record BaitShop
{
    public int CurrencyId { get; init; }
    public string? CurrencyName { get; init; }
    public uint CurrencyIcon { get; init; }
    public int Amount { get; init; }
    public int Quantity { get; init; }
    public int[] NpcIds { get; init; } = [];
}

public sealed record CraftIngredient
{
    public int Id { get; init; }
    public int Amount { get; init; }
    public string Name { get; init; } = "";
    public uint Icon { get; init; }
}

public sealed record BaitCraft
{
    public string Job { get; init; } = "";
    public int Level { get; init; }
    public int Yield { get; init; } = 1;
    public CraftIngredient[] Ingredients { get; init; } = [];
}

public sealed record BaitSources
{
    public int? Gil { get; init; }
    public int[]? VendorIds { get; init; }
    public BaitShop[]? Shops { get; init; }
    public BaitCraft[]? Crafts { get; init; }
}

public sealed record FishingBaitInfo
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public uint Icon { get; init; }
    public string? Description { get; init; }
    public BaitSources Sources { get; init; } = new();
}

public sealed record FishingPlace(int Id, string Name);

public sealed record FishingNpcInfo
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int? PlaceId { get; init; }
    public float? MapX { get; init; }
    public float? MapY { get; init; }
}

public sealed record WeatherTypeInfo(int Id, string Name, uint Icon);

public sealed record WeatherRateInfo(int TerritoryId, int[][] Rates);

public sealed record FishingReference
{
    public FishInfo[] Fish { get; init; } = [];
    public FishingSpotInfo[] Spots { get; init; } = [];
    public FishingBaitInfo[] Baits { get; init; } = [];
    public FishingPlace[] Places { get; init; } = [];
    public FishingNpcInfo[] Npcs { get; init; } = [];
    public WeatherTypeInfo[] WeatherTypes { get; init; } = [];
    public WeatherRateInfo[] WeatherRates { get; init; } = [];
}

public readonly record struct FishWindow(long Start, long End);

public enum FishState { Unknown, Always, Open, Upcoming, Route }

public readonly record struct FishStatus(FishState State, FishWindow Window = default);

/// <summary>Eorzea clock and fish windows, ported from the website's lib/eorzea.ts.</summary>
public static class Eorzea
{
    public const long HourMs = 175_000;
    public const long WeatherPeriodMs = 8 * HourMs;

    public static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public static double Hour(long realMs) => realMs / (double)HourMs % 24;

    public static string FormatTime(long realMs)
    {
        var minutes = (int)Math.Floor(Hour(realMs) * 60);
        return $"{minutes / 60:00}:{minutes % 60:00}";
    }

    public static string FormatHour(double hour)
    {
        var minutes = (int)Math.Round(hour * 60) % (24 * 60);
        return $"{minutes / 60:00}:{minutes % 60:00}";
    }

    public static long PeriodStart(long realMs) => realMs / WeatherPeriodMs * WeatherPeriodMs;

    public static int WeatherTarget(long realMs)
    {
        var unix = realMs / 1000;
        var bell = unix / 175;
        var increment = (bell + 8 - bell % 8) % 24;
        var seed = (uint)(unix / 4200 * 100 + increment);
        var step1 = (seed << 11) ^ seed;
        var step2 = (step1 >> 8) ^ step1;
        return (int)(step2 % 100);
    }

    public static int WeatherAt(int[][] rates, long realMs)
    {
        var target = WeatherTarget(realMs);
        foreach (var rate in rates)
            if (target < rate[1])
                return rate[0];
        return rates[^1][0];
    }

    private static double Span(double start, double end)
    {
        var span = ((end - start) % 24 + 24) % 24;
        return span == 0 ? 24 : span;
    }

    public static bool HasHourWindow(FishConditions c) => ((((c.EndHour ?? 24) - (c.StartHour ?? 0)) % 24) + 24) % 24 != 0;

    public static bool IsAlwaysOpen(FishConditions c) =>
        (c.Weather?.Length ?? 0) == 0 && (c.PreviousWeather?.Length ?? 0) == 0 && Span(c.StartHour ?? 0, c.EndHour ?? 24) >= 24;

    public static List<FishWindow> NextWindows(FishConditions c, int[][]? rates, long from, int count, int maxPeriods = 2000)
    {
        double start = c.StartHour ?? 0, end = c.EndHour ?? 24;
        (double, double)[] ranges = Span(start, end) >= 24 ? [(0, 24)] : start < end ? [(start, end)] : [(start, 24), (0, end)];
        var weather = c.Weather ?? [];
        var previousWeather = c.PreviousWeather ?? [];
        var weatherRates = weather.Length > 0 || previousWeather.Length > 0 ? rates : null;
        var windows = new List<FishWindow>();
        var periodStart = PeriodStart(from);
        var previous = weatherRates != null ? WeatherAt(weatherRates, periodStart - WeatherPeriodMs) : 0;
        for (var i = 0; i < maxPeriods && windows.Count <= count; i++, periodStart += WeatherPeriodMs)
        {
            var current = weatherRates != null ? WeatherAt(weatherRates, periodStart) : 0;
            var open = weatherRates == null
                       || ((weather.Length == 0 || weather.Contains(current)) && (previousWeather.Length == 0 || previousWeather.Contains(previous)));
            previous = current;
            if (!open)
                continue;
            var h0 = Math.Round(Hour(periodStart));
            foreach (var (a, b) in ranges)
            {
                var lo = Math.Max(a, h0);
                var hi = Math.Min(b, h0 + 8);
                if (lo >= hi)
                    continue;
                var window = new FishWindow(periodStart + (long)((lo - h0) * HourMs), periodStart + (long)((hi - h0) * HourMs));
                if (windows.Count > 0 && windows[^1].End == window.Start)
                    windows[^1] = windows[^1] with { End = window.End };
                else
                    windows.Add(window);
            }
        }
        return windows.Where(w => w.End > from).Take(count).ToList();
    }

    public static string FormatCountdown(long ms)
    {
        var total = Math.Max(0, (long)Math.Round(ms / 1000.0));
        long d = total / 86400, h = total % 86400 / 3600, m = total % 3600 / 60, s = total % 60;
        if (d > 0)
            return $"{d}d {h}h";
        return h > 0 ? $"{h}h {m:00}m" : $"{m}m {s:00}s";
    }
}

/// <summary>Fishing Log reference data from the website, merged with the game's own fish log for "caught".</summary>
public sealed class FishingService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static readonly TimeSpan StatusInterval = TimeSpan.FromSeconds(15);

    private readonly ApiClient apiClient;
    private readonly FishSyncService fishSync;
    private int loading;
    private string? loadedFrom;
    private static Dictionary<uint, uint>? placeTerritories;
    private DateTime nextStatus;
    private int statusBusy;

    public FishingReference? Reference { get; private set; }
    public Dictionary<int, FishInfo> Fish { get; private set; } = [];
    public Dictionary<int, FishingSpotInfo> Spots { get; private set; } = [];
    public Dictionary<int, FishingBaitInfo> Baits { get; private set; } = [];
    public Dictionary<int, string> Places { get; private set; } = [];
    public Dictionary<int, FishingNpcInfo> Npcs { get; private set; } = [];
    public Dictionary<int, string> WeatherNames { get; private set; } = [];
    public Dictionary<int, int[][]> Rates { get; private set; } = [];
    public HashSet<int> WebsiteCaught { get; private set; } = [];
    public Dictionary<int, FishStatus> Statuses { get; private set; } = [];
    public string? Error { get; private set; }
    public bool Loading => loading != 0;

    public FishingService(ApiClient apiClient, FishSyncService fishSync)
    {
        this.apiClient = apiClient;
        this.fishSync = fishSync;
    }

    public bool IsCaught(int fishId) => WebsiteCaught.Contains(fishId) || fishSync.CaughtIds.Contains((uint)fishId);

    /// <summary>Loads once per API address, so switching to a dev server reloads; an error waits for Retry.</summary>
    public void EnsureLoaded()
    {
        if (loadedFrom != Plugin.Configuration.ApiBaseUrl)
        {
            Reference = null;
            Error = null;
            WebsiteCaught = [];
            Statuses = [];
        }
        if (Reference == null && Error == null && !Loading)
            _ = LoadAsync();
    }

    public async Task LoadAsync()
    {
        if (Interlocked.Exchange(ref loading, 1) == 1)
            return;
        loadedFrom = Plugin.Configuration.ApiBaseUrl;
        try
        {
            if (Reference == null)
            {
                var reference = await apiClient.GetFishingReferenceAsync(JsonOptions);
                if (!reference.Ok || reference.Value == null)
                {
                    Error = reference.NotAvailable ? "The website doesn't have the Fishing Log yet." : $"Could not load the Fishing Log: {reference.Error}";
                    return;
                }
                Index(reference.Value);
            }
            if (!string.IsNullOrEmpty(Plugin.Configuration.PluginToken))
            {
                var progress = await apiClient.GetFishProgressAsync();
                if (progress.Ok && progress.Value != null)
                    WebsiteCaught = progress.Value.CaughtIds.Select(id => (int)id).ToHashSet();
            }
            Error = null;
            nextStatus = DateTime.MinValue;
        }
        finally
        {
            Volatile.Write(ref loading, 0);
        }
    }

    private void Index(FishingReference r)
    {
        Fish = r.Fish.ToDictionary(f => f.Id);
        Spots = r.Spots.ToDictionary(s => s.Id);
        Baits = r.Baits.ToDictionary(b => b.Id);
        Places = r.Places.ToDictionary(p => p.Id, p => p.Name);
        Npcs = r.Npcs.ToDictionary(n => n.Id);
        WeatherNames = r.WeatherTypes.ToDictionary(w => w.Id, w => w.Name);
        Rates = r.WeatherRates.ToDictionary(w => w.TerritoryId, w => w.Rates);
        Reference = r;
    }

    /// <summary>Recomputes every fish's status off the UI thread, at most every few seconds.</summary>
    public void RefreshStatuses()
    {
        if (Reference == null || DateTime.UtcNow < nextStatus || Interlocked.Exchange(ref statusBusy, 1) == 1)
            return;
        nextStatus = DateTime.UtcNow + StatusInterval;
        var fish = Reference.Fish;
        _ = Task.Run(() =>
        {
            try
            {
                var now = Eorzea.NowMs;
                Statuses = fish.ToDictionary(f => f.Id, f => Status(f, Windows(f, now, 1), now));
            }
            finally
            {
                Volatile.Write(ref statusBusy, 0);
            }
        });
    }

    /// <summary>Null when the windows can't be computed (weather rates missing); empty for always-open and ocean fish.</summary>
    public List<FishWindow>? Windows(FishInfo fish, long now, int count)
    {
        if (fish.Kind == "ocean" || Eorzea.IsAlwaysOpen(fish.Conditions))
            return [];
        var c = fish.Conditions;
        var territory = fish.SpotIds.Length > 0 && Spots.TryGetValue(fish.SpotIds[0], out var spot) ? spot.TerritoryId : null;
        var rates = territory is { } t && Rates.TryGetValue((int)t, out var r) ? r : null;
        if (rates == null && ((c.Weather?.Length ?? 0) > 0 || (c.PreviousWeather?.Length ?? 0) > 0))
            return null;
        return Eorzea.NextWindows(c, rates, now, count);
    }

    public static FishStatus Status(FishInfo fish, List<FishWindow>? windows, long now)
    {
        if (fish.Kind == "ocean")
            return new FishStatus(FishState.Route);
        if (Eorzea.IsAlwaysOpen(fish.Conditions))
            return new FishStatus(FishState.Always);
        var next = windows?.FirstOrDefault(w => w.End > now);
        if (next is not { End: > 0 } window)
            return new FishStatus(FishState.Unknown);
        return new FishStatus(window.Start <= now ? FishState.Open : FishState.Upcoming, window);
    }

    public static long Rank(FishStatus s, long now) => s.State switch
    {
        FishState.Open => s.Window.End - now,
        FishState.Upcoming => 10_000_000_000_000 + s.Window.Start - now,
        FishState.Always => 20_000_000_000_000,
        FishState.Route => 30_000_000_000_000,
        _ => 40_000_000_000_000,
    };

    public static string StatusText(FishStatus s, long now) => s.State switch
    {
        FishState.Always => "Always available",
        FishState.Open => $"Open, {Eorzea.FormatCountdown(s.Window.End - now)} left",
        FishState.Upcoming => $"Opens in {Eorzea.FormatCountdown(s.Window.Start - now)}",
        FishState.Route => "Ocean voyage",
        _ => "Unknown",
    };

    public string ItemName(int id) =>
        Fish.TryGetValue(id, out var f) ? f.Name : Baits.TryGetValue(id, out var b) ? b.Name : $"#{id}";

    public uint ItemIcon(int id) =>
        Baits.TryGetValue(id, out var b) ? b.Icon : Fish.TryGetValue(id, out var f) ? f.Icon : 0;

    public string PlaceName(int? id) => id is { } p && Places.TryGetValue(p, out var name) ? name : "";

    public string SpotLabel(int spotId)
    {
        if (!Spots.TryGetValue(spotId, out var spot))
            return "Location unknown";
        var zone = PlaceName(spot.ZoneId);
        return zone.Length > 0 && zone != spot.Name ? $"{spot.Name}, {zone}" : spot.Name;
    }

    public static readonly Dictionary<string, string> TugMarks = new() { ["light"] = "!", ["medium"] = "!!", ["heavy"] = "!!!" };

    /// <summary>The catch as plain ordered steps, matching the website's catchSteps.</summary>
    public List<string> CatchSteps(FishInfo fish)
    {
        var c = fish.Conditions;
        var steps = new List<string>();
        if (c.Folklore != null && (c.Folklore.GetValueOrDefault("en") ?? c.Folklore.Values.FirstOrDefault(v => v != null)) is { } book)
            steps.Add($"Read the folklore tome {book} first.");
        if (c.Predators.Length > 0)
        {
            var predators = string.Join(", ", c.Predators.Select(p => $"{p[1]} × {ItemName(p[0])}"));
            steps.Add(c.IntuitionSeconds is { } seconds
                ? $"Catch {predators} to trigger Fisher's Intuition. It lasts {seconds}s."
                : $"Catch {predators} to trigger Fisher's Intuition.");
        }
        if (fish.Kind == "ocean")
        {
            if (c.Spectral == true)
                steps.Add("It only bites during a spectral current.");
            if (c.OceanTimes is { Length: > 0 and < 3 } times)
                steps.Add($"Fish on a {string.Join(" / ", times)} voyage stop.");
        }
        else
        {
            if (Eorzea.HasHourWindow(c))
                steps.Add($"Be there between ET {Eorzea.FormatHour(c.StartHour ?? 0)} and {Eorzea.FormatHour(c.EndHour ?? 24)}.");
            if (c.PreviousWeather is { Length: > 0 } previous)
                steps.Add($"The previous weather must be {Weathers(previous)}.");
            if (c.Weather is { Length: > 0 } weather)
                steps.Add($"The weather must be {Weathers(weather)}.");
        }
        if (c.Snagging == true)
            steps.Add("Turn on Snagging.");
        if (c.Lure == "ambitious")
            steps.Add("Use Ambitious Lure.");
        else if (c.Lure == "modest")
            steps.Add("Use Modest Lure.");
        for (var i = 0; i < c.BaitChain.Length; i++)
        {
            if (i > 0)
                steps.Add($"Mooch the {ItemName(c.BaitChain[i])} you catch.");
            else if (c.AltBaits is { Length: > 0 })
                steps.Add($"Cast with one of: {string.Join(", ", StartBaits(c).Select(ItemName))}.");
            else
                steps.Add($"Cast with {ItemName(c.BaitChain[0])}.");
        }
        if (c.Gig != null)
            steps.Add($"Gig the {c.Gig} shadow.");
        if (c.Tug != null)
        {
            var tug = $"On a {c.Tug} tug ({TugMarks.GetValueOrDefault(c.Tug, "")})";
            steps.Add(c.Hookset switch
            {
                "precision" => $"{tug}, use Precision Hookset.",
                "powerful" => $"{tug}, use Powerful Hookset.",
                _ => $"{tug}, hook it.",
            });
        }
        return steps;
    }

    /// <summary>The first bait and the ones that can replace it.</summary>
    public static int[] StartBaits(FishConditions c) => c.BaitChain.Length == 0 ? [] : [c.BaitChain[0], .. c.AltBaits ?? []];

    private string Weathers(int[] ids) => string.Join(", ", ids.Select(id => WeatherNames.GetValueOrDefault(id, $"#{id}")));

    public bool CanFlag(FishingSpotInfo spot) => spot is { TerritoryId: not null, MapX: not null, MapY: not null };

    public static void OpenMap(uint territoryId, float x, float y)
    {
        var territory = Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoryId);
        if (territory is not { } row || row.Map.RowId == 0)
            return;
        Plugin.GameGui.OpenMapWithMapLink(new MapLinkPayload(territoryId, row.Map.RowId, x, y));
    }

    public void OpenSpotMap(FishingSpotInfo spot)
    {
        if (CanFlag(spot))
            OpenMap(spot.TerritoryId!.Value, spot.MapX!.Value, spot.MapY!.Value);
    }

    public bool OpenNpcMap(FishingNpcInfo npc) =>
        npc.PlaceId is { } place && npc.MapX is { } x && npc.MapY is { } y && OpenPlaceMap((uint)place, x, y);

    /// <summary>The first territory with that PlaceName and a map holds the flag.</summary>
    public static bool OpenPlaceMap(uint placeId, float x, float y)
    {
        placeTerritories ??= Plugin.DataManager.GetExcelSheet<TerritoryType>()
            .Where(t => t.Map.RowId != 0 && t.PlaceName.RowId != 0)
            .GroupBy(t => t.PlaceName.RowId)
            .ToDictionary(g => g.Key, g => g.First().RowId);
        if (!placeTerritories.TryGetValue(placeId, out var territory))
            return false;
        OpenMap(territory, x, y);
        return true;
    }
}
