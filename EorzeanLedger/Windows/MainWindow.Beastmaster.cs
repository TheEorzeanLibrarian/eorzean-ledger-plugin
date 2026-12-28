using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Utility;
using EorzeanLedger.Services;

namespace EorzeanLedger.Windows;

public partial class MainWindow
{
    private uint? selectedBeast;
    private Dictionary<uint, string>? placeRegions;

    // Region of a zone's PlaceName, e.g. Lower La Noscea -> La Noscea. Duties and unknown places fall under "Other".
    private string BeastRegion(BeastInfo beast)
    {
        placeRegions ??= Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>()
            .Where(t => t.PlaceName.RowId != 0 && t.PlaceNameRegion.RowId != 0 && t.Map.RowId != 0)
            .GroupBy(t => t.PlaceName.RowId)
            .ToDictionary(g => g.Key, g => g.First().PlaceNameRegion.Value.Name.ExtractText());
        return beast.PlaceId is { } place && placeRegions.TryGetValue(place, out var region) && region.Length > 0 ? region : "Other";
    }

    private void DrawBeastmasterTab()
    {
        _ = beastmasterSync.LoadReferenceAsync();
        var busy = beastmasterSync.IsBusy;
        ImGui.BeginDisabled(busy || !Plugin.ClientState.IsLoggedIn);
        if (ImGui.Button(busy ? "Syncing..." : "Sync now"))
            beastmasterSync.OpenBestiary();
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Opens the Master's Bestiary: the game only loads your captures once it has been opened.");
        Flow(false, ButtonWidth("Master's Bestiary"));
        ImGui.BeginDisabled(!Plugin.ClientState.IsLoggedIn);
        if (ImGui.Button("Master's Bestiary"))
            beastmasterSync.OpenBestiary();
        ImGui.EndDisabled();
        Flow(false, ButtonWidth("Master's Bestiary (website)"));
        if (ImGui.Button("Master's Bestiary (website)"))
            Util.OpenLink($"{SiteBaseUrl()}/beastmaster");
        ImGui.TextUnformatted(beastmasterSync.Status);
        if (beastmasterSync.LastSyncedAt is { } synced)
            ImGui.TextDisabled($"Last synced to the website: {synced.LocalDateTime:g}");

        var beasts = beastmasterSync.Beasts;
        var captured = beastmasterSync.CapturedIds;
        var count = beasts.Count(b => captured.Contains(b.Id));
        ImGui.ProgressBar(beasts.Length == 0 ? 0 : (float)count / beasts.Length, new Vector2(-1, 0), $"{count} / {beasts.Length} beasts");
        var hideCaptured = Plugin.Configuration.HideCapturedBeasts;
        if (ImGui.Checkbox("Hide captured beasts", ref hideCaptured))
        {
            Plugin.Configuration.HideCapturedBeasts = hideCaptured;
            Plugin.Configuration.Save();
        }
        ImGui.SameLine();
        var byRegion = Plugin.Configuration.GroupBeastsByRegion;
        if (ImGui.Checkbox("Group by region", ref byRegion))
        {
            Plugin.Configuration.GroupBeastsByRegion = byRegion;
            Plugin.Configuration.Save();
        }
        if (hideCaptured)
            beasts = beasts.Where(b => !captured.Contains(b.Id)).ToArray();

        var height = ImGui.GetContentRegionAvail().Y;
        if (!ImGui.BeginTable("BeastPanes", 2, ImGuiTableFlags.Resizable | ImGuiTableFlags.BordersInnerV, new Vector2(0, height)))
            return;
        ImGui.TableSetupColumn("List", ImGuiTableColumnFlags.WidthStretch, 0.4f);
        ImGui.TableSetupColumn("Detail", ImGuiTableColumnFlags.WidthStretch, 0.6f);
        var inner = new Vector2(0, height - ImGui.GetStyle().CellPadding.Y * 2);
        ImGui.TableNextColumn();
        if (ImGui.BeginChild("BeastList", inner))
            DrawBeastList(beasts);
        ImGui.EndChild();
        ImGui.TableNextColumn();
        if (ImGui.BeginChild("BeastDetail", inner)
            && (beasts.FirstOrDefault(b => b.Id == selectedBeast) ?? beasts.FirstOrDefault()) is { } beast)
            DrawBeastDetail(beast);
        ImGui.EndChild();
        ImGui.EndTable();
    }

    private void DrawBeastList(BeastInfo[] beasts)
    {
        var size = ImGui.GetTextLineHeightWithSpacing() * 1.5f;
        // RowHover tints table rows, so the list must be a table.
        if (!ImGui.BeginTable("BeastTable", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
            return;
        ImGui.TableSetupColumn("##Icon", ImGuiTableColumnFlags.WidthFixed, size);
        ImGui.TableSetupColumn("Beast", ImGuiTableColumnFlags.WidthStretch);
        if (!Plugin.Configuration.GroupBeastsByRegion)
        {
            DrawBeastRows(beasts, size);
            ImGui.EndTable();
            return;
        }
        // Regions in bestiary order of their first beast; zones grouped inside each region, "Other" last.
        var groups = beasts.GroupBy(BeastRegion).OrderBy(g => g.Key == "Other").ThenBy(g => g.Min(b => b.Id));
        foreach (var group in groups)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TableNextColumn();
            var done = group.Count(b => beastmasterSync.CapturedIds.Contains(b.Id));
            ImGui.TextColored(Theme.Accent, $"{group.Key} ({done}/{group.Count()})");
            DrawBeastRows(group.OrderBy(b => b.Location).ThenBy(b => b.Id), size);
        }
        ImGui.EndTable();
    }

    private void DrawBeastRows(IEnumerable<BeastInfo> beasts, float size)
    {
        foreach (var beast in beasts)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var top = ImGui.GetCursorScreenPos().Y;
            DrawIcon(beast.Icon, size);
            var bottom = ImGui.GetItemRectMax().Y;
            ImGui.TableNextColumn();
            var label = $"{beast.Id}. {beast.Name}";
            if (beastmasterSync.CapturedIds.Contains(beast.Id))
                ImGui.TextColored(Collected, label);
            else
                ImGui.TextUnformatted(label);
            if (Plugin.Configuration.GroupBeastsByRegion && beast.Location is { } zone)
                ImGui.TextDisabled(zone);
            if (RowHover(top, Math.Max(bottom, ImGui.GetItemRectMax().Y), selectedBeast == beast.Id) && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                selectedBeast = beast.Id;
        }
    }

    // The capture text names the wild monster to Gauge, which often differs from the bestiary name.
    private static string? CaptureTarget(string? captureMethod) =>
        captureMethod == null ? null : System.Text.RegularExpressions.Regex.Match(captureMethod, "use Gauge on (.+?), weaken") is { Success: true } m ? m.Groups[1].Value : null;

    private void DrawBeastDetail(BeastInfo beast)
    {
        var reference = beastmasterSync.Reference.GetValueOrDefault(beast.Id);
        DrawIcon(beast.Icon, 48);
        ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.TextDisabled($"Master's Bestiary no. {beast.Id}");
        using (Plugin.Theme.PushHeading())
            ImGui.TextUnformatted(beast.Name);
        if (beastmasterSync.CapturedIds.Contains(beast.Id))
            ImGui.TextColored(Collected, "Captured");
        else
            ImGui.TextDisabled("Not captured yet");
        if (!beastmasterSync.CapturedIds.Contains(beast.Id) && CaptureTarget(reference?.CaptureMethod) is { } target)
            ImGui.TextColored(Theme.Accent, $"Capture: {target}");
        ImGui.EndGroup();
        ImGui.SameLine();
        WebsiteButton($"beast{beast.Id}", $"{SiteBaseUrl()}/beastmaster/{Slugify(beast.Name)}-{beast.Id}");

        ImGui.PushTextWrapPos(0);
        if (beast.Description.Length > 0)
            ImGui.TextDisabled(beast.Description);

        ImGui.Separator();
        ImGui.TextUnformatted("Where");
        ImGui.TextWrapped(beast.Location ?? "Unknown");
        var coords = reference is { MapX: { } rx, MapY: { } ry }
            ? (rx, ry)
            : BeastmasterSyncService.MapOverrides.TryGetValue(beast.Id, out var fallback) ? fallback : ((float, float)?)null;
        if (beast.PlaceId is { } place && coords is var (x, y))
        {
            if (ImGui.SmallButton($"Map flag##beast{beast.Id}"))
                FishingService.OpenPlaceMap(place, x, y);
            ImGui.SameLine();
            ImGui.TextDisabled($"X {x:0.0}, Y {y:0.0}");
        }

        ImGui.Separator();
        ImGui.TextUnformatted("How to capture");
        ImGui.TextWrapped(reference?.CaptureMethod ?? "No capture details loaded yet.");
        ImGui.PopTextWrapPos();
    }
}
