using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets.Experimental;

// XBMPet is only in Lumina's experimental sheets so far.
#pragma warning disable PendingExcelSchema

namespace EorzeanLedger.Services;

/// <summary>PlaceId is set when the game places the beast in a zone; duties have only a name.</summary>
public sealed record BeastInfo(uint Id, string Name, uint Icon, string Description, string? Location, uint? PlaceId);

/// <summary>Reads Master's Bestiary captures from the client and pushes their XBMPet ids. Pushes are additive server-side.</summary>
public sealed class BeastmasterSyncService : IDisposable
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(10);

    private readonly ApiClient apiClient;
    private int busy;
    private uint[] lastPushed = [];
    private int lastSeenCount = -1;
    private DateTime nextCheck;
    private DateTime loggedInAt = DateTime.UtcNow;
    private bool manualSyncPending;

    public BeastInfo[] Beasts { get; }
    public HashSet<uint> CapturedIds { get; private set; } = [];
    public DateTimeOffset? LastSyncedAt { get; private set; }
    public string Status { get; private set; } = "Not synced yet.";
    public bool IsBusy => busy != 0;

    // Login timing: the server sends the capture list some time after login.
    public bool ListReceived { get; private set; }
    public int RawUnlockedBits { get; private set; }
    public TimeSpan? FirstCapturesAfterLogin { get; private set; }

    // XBMPet row 33 (Coeurl) lists Outer La Noscea, but Master Coeurl spawns in Upper La Noscea (PlaceName 34).
    private static readonly Dictionary<uint, uint> PlaceOverrides = new()
    {
        [33] = 34,
    };

    public static readonly Dictionary<uint, (float X, float Y)> MapOverrides = new()
    {
        [33] = (9f, 21f),
    };

    public BeastmasterSyncService(ApiClient apiClient)
    {
        this.apiClient = apiClient;
        Beasts = Plugin.DataManager.GetExcelSheet<XBMPet>()
            .Where(row => row.Pet.RowId != 0)
            .Select(row => new BeastInfo(row.RowId, Capitalize(row.Pet.Value.Name.ExtractText()), row.Icon, row.Description.ExtractText(),
                LocationName(row), EffectivePlaceId(row)))
            .ToArray();
        Plugin.ClientState.Login += OnLogin;
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
        Plugin.Framework.Update += OnUpdate;
        if (!string.IsNullOrEmpty(Plugin.Configuration.PluginToken))
            _ = LoadProgressAsync();
        if (Plugin.ClientState.IsLoggedIn)
            OnAutoTrigger();
    }

    public void Dispose()
    {
        Plugin.ClientState.Login -= OnLogin;
        Plugin.ClientState.TerritoryChanged -= OnTerritoryChanged;
        Plugin.Framework.Update -= OnUpdate;
    }

    /// <summary>Spawn coordinates and capture text from the website, keyed by XBMPet id.</summary>
    public Dictionary<uint, BeastReference> Reference { get; private set; } = [];

    private static uint? EffectivePlaceId(XBMPet row) =>
        PlaceOverrides.TryGetValue(row.RowId, out var placeId) ? placeId : row.LocationKey == 1 ? row.Location.RowId : null;

    private static string? PlaceNameText(uint placeId) =>
        Capitalize(Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.PlaceName>().GetRowOrDefault(placeId)?.Name.ExtractText() ?? "") is { Length: > 0 } name ? name : null;

    private static string? LocationName(XBMPet row)
    {
        if (PlaceOverrides.TryGetValue(row.RowId, out var placeId))
            return PlaceNameText(placeId);
        return (row.LocationKey switch
        {
            1 => PlaceNameText(row.Location.RowId),
            2 => Capitalize(Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ContentFinderCondition>().GetRowOrDefault(row.Location.RowId)?.Name.ExtractText() ?? ""),
            _ => null,
        }) is { Length: > 0 } name ? name : null;
    }

    private int referenceRequested;

    /// <summary>Called every frame by the tab; only the first call fetches. shortcut: a failed fetch is not retried until the plugin reloads.</summary>
    public async Task LoadReferenceAsync()
    {
        if (Interlocked.Exchange(ref referenceRequested, 1) == 1)
            return;
        var result = await apiClient.GetBeastReferenceAsync();
        if (result is { Ok: true, Value: { } expansions })
            Reference = expansions.SelectMany(e => e.Monsters).Where(m => m.GameId != null).ToDictionary(m => m.GameId!.Value);
    }

    /// <summary>The server only sends captures once the Master's Bestiary has been opened; opening it lets the next check sync.</summary>
    public unsafe void OpenBestiary()
    {
        var agent = AgentXBMMonsterNotebook.Instance();
        if (agent == null)
            return;
        if (!agent->IsAgentActive())
            agent->Show();
        manualSyncPending = true;
        nextCheck = DateTime.UtcNow + TimeSpan.FromSeconds(1);
        Status = "Opened the Master's Bestiary; syncing once it loads.";
    }

    private static string Capitalize(string name) =>
        string.Join(' ', name.Split(' ').Select(word => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..]));

    private void OnLogin()
    {
        loggedInAt = DateTime.UtcNow;
        FirstCapturesAfterLogin = null;
        lastSeenCount = -1;
        OnAutoTrigger();
    }

    private void OnTerritoryChanged(uint _) => OnAutoTrigger();

    private void OnAutoTrigger()
    {
        if (Plugin.Configuration.AutoSyncBeastmaster && !string.IsNullOrEmpty(Plugin.Configuration.PluginToken))
            _ = SyncAsync(force: false);
    }

    // A new capture, or the list arriving after login, changes the count; sync then.
    private void OnUpdate(Dalamud.Plugin.Services.IFramework framework)
    {
        if (DateTime.UtcNow < nextCheck || !Plugin.ClientState.IsLoggedIn)
            return;
        nextCheck = DateTime.UtcNow + CheckInterval;
        var count = ReadCaptured().Length;
        if (manualSyncPending && count > 0)
        {
            manualSyncPending = false;
            lastSeenCount = count;
            _ = SyncAsync(force: true);
            return;
        }
        if (count == lastSeenCount)
            return;
        var first = lastSeenCount == -1;
        lastSeenCount = count;
        if (!first || count > 0)
            OnAutoTrigger();
    }

    private async Task LoadProgressAsync()
    {
        var progress = await apiClient.GetBeastmasterProgressAsync();
        if (progress is { Ok: true, Value: { } value })
        {
            CapturedIds = [.. value.CapturedIds];
            LastSyncedAt ??= value.LastSyncedAt;
        }
    }

    /// <summary>Pushes the captured set if it changed since the last push (or always when forced).</summary>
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

            var captured = await Plugin.Framework.RunOnFrameworkThread(ReadCaptured);
            // Before the server's list arrives every bit reads 0; pushing that adds nothing.
            if (captured.Length == 0 && !force)
            {
                Status = "Waiting for the bestiary list from the server.";
                return;
            }
            if (!force && captured.SequenceEqual(lastPushed))
                return;

            var push = await apiClient.PushBeastmasterAsync(captured);
            if (push.NotAvailable)
            {
                Status = "The website doesn't support Beastmaster sync yet.";
                return;
            }
            if (!push.Ok || push.Value == null)
            {
                Status = $"Sync failed: {push.Error}";
                return;
            }
            lastPushed = captured;
            CapturedIds = [.. CapturedIds, .. captured];
            LastSyncedAt = DateTimeOffset.Now;
            Status = push.Value.NewlyCapturedCount > 0
                ? $"Synced: {push.Value.NewlyCapturedCount} new beast(s) added."
                : "Synced: nothing new.";
        }
        finally
        {
            Volatile.Write(ref busy, 0);
        }
    }

    private unsafe uint[] ReadCaptured()
    {
        var agent = AgentXBMMonsterNotebook.Instance();
        if (agent == null)
            return [];
        ListReceived = agent->IsNewPetListReceived;
        RawUnlockedBits = 0;
        foreach (var bits in agent->UnlockedPets)
            RawUnlockedBits += BitOperations.PopCount(bits);
        var captured = Beasts.Where(beast => agent->IsPetUnlocked(beast.Id)).Select(beast => beast.Id).Order().ToArray();
        if (captured.Length > 0 && FirstCapturesAfterLogin == null)
            FirstCapturesAfterLogin = DateTime.UtcNow - loggedInAt;
        return captured;
    }
}
