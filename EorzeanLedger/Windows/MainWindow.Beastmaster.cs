using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using EorzeanLedger.Services;

namespace EorzeanLedger.Windows;

public partial class MainWindow
{
    private uint? selectedBeast;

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
        ImGui.SameLine();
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
            if (RowHover(top, bottom, selectedBeast == beast.Id) && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                selectedBeast = beast.Id;
        }
        ImGui.EndTable();
    }

    private void DrawBeastDetail(BeastInfo beast)
    {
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
        ImGui.EndGroup();
        ImGui.SameLine();
        WebsiteButton($"beast{beast.Id}", $"{SiteBaseUrl()}/beastmaster/{Slugify(beast.Name)}-{beast.Id}");

        ImGui.PushTextWrapPos(0);
        if (beast.Description.Length > 0)
            ImGui.TextDisabled(beast.Description);

        var reference = beastmasterSync.Reference.GetValueOrDefault(beast.Id);
        ImGui.Separator();
        ImGui.TextUnformatted("Where");
        ImGui.TextWrapped(beast.Location ?? "Unknown");
        if (beast.PlaceId is { } place && reference is { MapX: { } x, MapY: { } y })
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
