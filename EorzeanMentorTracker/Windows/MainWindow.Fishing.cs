using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Textures;
using Dalamud.Utility;
using EorzeanMentorTracker.Services;

namespace EorzeanMentorTracker.Windows;

public partial class MainWindow
{
    private const int FishPage = 100;
    private static Vector4 OpenColor => Theme.Good;
    private static Vector4 Muted => Theme.Faint;
    private static readonly string[] FishKinds = ["All", "Fish", "Spearfishing", "Ocean fishing"];
    private static readonly string[] FishKindIds = ["", "fish", "spearfish", "ocean"];
    private static readonly Dictionary<string, string> Crafters = new()
    {
        ["CRP"] = "Carpenter", ["BSM"] = "Blacksmith", ["ARM"] = "Armorer", ["GSM"] = "Goldsmith",
        ["LTW"] = "Leatherworker", ["WVR"] = "Weaver", ["ALC"] = "Alchemist", ["CUL"] = "Culinarian",
    };

    private string fishSearch = string.Empty;
    private int fishKind;
    private bool fishUncaught = true;
    private bool fishOpenNow;
    private bool fishBigOnly;
    private int fishShown = FishPage;
    private int? selectedFish;
    private int? selectedBait;
    private int selectedSpot;
    private int? shownFish;
    private (int Fish, long Minute, List<FishWindow>? Windows) windowCache;

    private void DrawFishingTab()
    {
        fishing.EnsureLoaded();
        fishing.RefreshStatuses();
        var now = Eorzea.NowMs;

        DrawFishingHeader(now);
        if (fishing.Error != null)
        {
            ImGui.TextColored(Warning, fishing.Error);
            ImGui.SameLine();
            if (ImGui.SmallButton("Retry"))
                _ = fishing.LoadAsync();
        }
        if (fishing.Reference == null)
        {
            ImGui.TextDisabled(fishing.Loading ? "Loading the Fishing Log..." : "Fishing Log not loaded.");
            return;
        }

        var shown = FilteredFish(now);
        DrawFishFilters(shown.Count);

        var height = ImGui.GetContentRegionAvail().Y;
        if (!ImGui.BeginTable("FishPanes", 2, ImGuiTableFlags.Resizable | ImGuiTableFlags.BordersInnerV, new Vector2(0, height)))
            return;
        ImGui.TableSetupColumn("List", ImGuiTableColumnFlags.WidthStretch, 0.45f);
        ImGui.TableSetupColumn("Detail", ImGuiTableColumnFlags.WidthStretch, 0.55f);
        ImGui.TableNextColumn();
        if (ImGui.BeginChild("FishList", new Vector2(0, height - ImGui.GetStyle().CellPadding.Y * 2)))
            DrawFishList(shown, now);
        ImGui.EndChild();
        ImGui.TableNextColumn();
        if (ImGui.BeginChild("FishDetail", new Vector2(0, height - ImGui.GetStyle().CellPadding.Y * 2)))
        {
            if (selectedBait is { } baitId && fishing.Baits.TryGetValue(baitId, out var bait))
                DrawBaitDetail(bait, now);
            else if ((selectedFish ?? shown.FirstOrDefault()?.Id) is { } fishId && fishing.Fish.TryGetValue(fishId, out var fish))
                DrawFishDetail(fish, now);
            else
                ImGui.TextDisabled("Pick a fish to see how to catch it.");
        }
        ImGui.EndChild();
        ImGui.EndTable();
    }

    // Keeps the next item on this line when it fits, otherwise starts a new line.
    private static void Flow(bool first, float width)
    {
        if (first)
            return;
        ImGui.SameLine();
        if (ImGui.GetContentRegionAvail().X < width)
            ImGui.NewLine();
    }

    private static float CheckWidth(string label) => ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(label).X;

    private static float ButtonWidth(string label) => ImGui.CalcTextSize(label).X + ImGui.GetStyle().FramePadding.X * 2;

    private static void MutedWrapped(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    private void DrawFishingHeader(long now)
    {
        var busy = fishSync.IsBusy;
        ImGui.BeginDisabled(busy || !Plugin.ClientState.IsLoggedIn);
        if (ImGui.Button(busy ? "Syncing..." : "Sync now"))
            _ = SyncFishAsync();
        ImGui.EndDisabled();
        Flow(false, ButtonWidth("Fishing Log"));
        if (ImGui.Button("Fishing Log"))
            OpenGameFishingLog();
        Flow(false, ButtonWidth("Fishing Log (website)"));
        if (ImGui.Button("Fishing Log (website)"))
            Util.OpenLink($"{SiteBaseUrl()}/fishing");
        var clock = $"Eorzea time {Eorzea.FormatTime(now)}";
        Flow(false, ImGui.CalcTextSize(clock).X);
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), ImGui.GetWindowContentRegionMax().X - ImGui.CalcTextSize(clock).X));
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(clock);

        var caught = fishing.Reference?.Fish.Count(f => fishing.IsCaught(f.Id)) ?? 0;
        var total = fishing.Reference?.Fish.Length ?? 0;
        ImGui.TextWrapped(total > 0 ? $"{caught} / {total} caught (game fish log and the website). {fishSync.Status}" : fishSync.Status);

        if (!ImGui.CollapsingHeader("Bite time sharing"))
            return;
        var share = Plugin.Configuration.SharesBiteTimes();
        if (ImGui.Checkbox("Share bite times with the Fishing Log", ref share))
        {
            Plugin.Configuration.ShareBiteTimes = share;
            Plugin.Configuration.Save();
        }
        ImGui.TextDisabled("On while fish sync is on, unless you turn it off here. Each landed fish sends its bait and bite time; escaped fish are not sent.");
        ImGui.TextUnformatted(biteTimer.LastBite is { } last ? $"Last bite: {last}" : "No bite recorded this session.");
        ImGui.TextUnformatted($"Waiting to send: {biteTimer.Queued}   Sent this session: {biteTimer.Sent}");
        if (biteTimer.Error != null)
            ImGui.TextColored(Warning, biteTimer.Error);
        if (biteTimer.Queued > 0 && ImGui.SmallButton("Send now"))
            _ = biteTimer.FlushAsync();
    }

    // MainCommand 29 is the game's own Fishing Log, the same as opening it from the main menu.
    private static unsafe void OpenGameFishingLog() =>
        FFXIVClientStructs.FFXIV.Client.UI.UIModule.Instance()->ExecuteMainCommand(29);

    private async System.Threading.Tasks.Task SyncFishAsync()
    {
        await fishSync.SyncAsync(force: true);
        await fishing.LoadAsync();
    }

    private void DrawFishFilters(int count)
    {
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.35f);
        if (ImGui.InputTextWithHint("##FishSearch", "Search fish, spot or bait", ref fishSearch, 100))
            fishShown = FishPage;
        Flow(false, 160);
        ImGui.SetNextItemWidth(160);
        if (ImGui.Combo("##FishKind", ref fishKind, FishKinds, FishKinds.Length))
            fishShown = FishPage;
        Flow(false, CheckWidth("Not caught"));
        ImGui.Checkbox("Not caught", ref fishUncaught);
        Flow(false, CheckWidth("Open now"));
        ImGui.Checkbox("Open now", ref fishOpenNow);
        Flow(false, CheckWidth("Big fish"));
        ImGui.Checkbox("Big fish", ref fishBigOnly);
        var counted = $"{count} fish";
        Flow(false, ImGui.CalcTextSize(counted).X);
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(counted);
    }

    private List<FishInfo> FilteredFish(long now)
    {
        var kind = FishKindIds[fishKind];
        var query = fishSearch.Trim();
        var statuses = fishing.Statuses;
        return fishing.Reference!.Fish
            .Where(f => fishing.IsCaught(f.Id) || !websiteSettings.IsSpoiler(f.Patch))
            .Where(f => kind.Length == 0 || f.Kind == kind)
            .Where(f => !fishUncaught || !fishing.IsCaught(f.Id))
            .Where(f => !fishBigOnly || f.BigFish)
            .Where(f => !fishOpenNow || statuses.GetValueOrDefault(f.Id).State is FishState.Open or FishState.Always)
            .Where(f => query.Length == 0
                        || f.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || (f.SpotIds.Length > 0 && fishing.SpotLabel(f.SpotIds[0]).Contains(query, StringComparison.OrdinalIgnoreCase))
                        || f.Conditions.BaitChain.Concat(f.Conditions.AltBaits ?? []).Any(id => fishing.ItemName(id).Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(f => FishingService.Rank(statuses.GetValueOrDefault(f.Id), now))
            .ThenBy(f => f.Name)
            .ToList();
    }

    private void DrawFishList(List<FishInfo> shown, long now)
    {
        var size = ImGui.GetTextLineHeightWithSpacing() * 1.6f;
        if (!ImGui.BeginTable("FishTable", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
            return;
        ImGui.TableSetupColumn("##Icon", ImGuiTableColumnFlags.WidthFixed, size);
        ImGui.TableSetupColumn("Fish", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthFixed);
        foreach (var fish in shown.Take(fishShown))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var top = ImGui.GetCursorScreenPos().Y;
            DrawIcon(fish.Icon, size);
            var bottom = ImGui.GetItemRectMax().Y;

            ImGui.TableNextColumn();
            ImGui.PushTextWrapPos(0);
            if (fishing.IsCaught(fish.Id))
                ImGui.TextColored(Collected, fish.Name);
            else
                ImGui.TextUnformatted(fish.Name);
            ImGui.PopTextWrapPos();
            if (fish.SpotIds.Length > 0)
                MutedWrapped(fishing.SpotLabel(fish.SpotIds[0]));
            bottom = Math.Max(bottom, ImGui.GetItemRectMax().Y);

            ImGui.TableNextColumn();
            DrawStatus(fishing.Statuses.GetValueOrDefault(fish.Id), now);
            if (fish.BigFish)
            {
                DrawBigFishBadge();
                ImGui.SameLine();
            }
            ImGui.TextDisabled($"Patch {fish.Patch}");
            bottom = Math.Max(bottom, ImGui.GetItemRectMax().Y);

            if (RowHover(top, bottom, selectedFish == fish.Id && selectedBait == null) && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                SelectFish(fish, flag: true);
        }
        ImGui.EndTable();
        if (shown.Count > fishShown && ImGui.Button($"Show {Math.Min(FishPage, shown.Count - fishShown)} more", new Vector2(-1, 0)))
            fishShown += FishPage;
    }

    // The whole row is the click target: tint it on hover and when selected, report hover for clicks.
    private static bool RowHover(float top, float bottom, bool selected)
    {
        var x = ImGui.GetWindowPos().X;
        var min = new Vector2(x, top - ImGui.GetStyle().CellPadding.Y);
        var max = new Vector2(x + ImGui.GetWindowWidth(), bottom + ImGui.GetStyle().CellPadding.Y);
        var hovered = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max, false);
        if (selected || hovered)
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(selected ? ImGuiCol.HeaderActive : ImGuiCol.HeaderHovered));
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        return hovered;
    }

    private static void DrawBigFishBadge()
    {
        using (Plugin.PluginInterface.UiBuilder.IconFontHandle.Push())
            ImGui.TextColored(Theme.Rule, FontAwesomeIcon.Crown.ToIconString());
        ImGui.SameLine(0, 4);
        ImGui.TextColored(Theme.Rule, "Big fish");
    }

    private void SelectFish(FishInfo fish, bool flag)
    {
        selectedFish = fish.Id;
        selectedBait = null;
        selectedSpot = 0;
        if (flag && fish.SpotIds.Length > 0 && fishing.Spots.TryGetValue(fish.SpotIds[0], out var spot))
            fishing.OpenSpotMap(spot);
    }

    private static void DrawStatus(FishStatus status, long now)
    {
        var text = FishingService.StatusText(status, now);
        if (status.State == FishState.Open)
            ImGui.TextColored(OpenColor, text);
        else if (status.State == FishState.Unknown)
            ImGui.TextColored(Muted, text);
        else
            ImGui.TextUnformatted(text);
    }

    private static void DrawIcon(uint iconId, float size)
    {
        if (iconId == 0)
        {
            ImGui.Dummy(new Vector2(size));
            return;
        }
        ImGui.Image(Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty().Handle, new Vector2(size));
    }

    private void DrawFishDetail(FishInfo fish, long now)
    {
        shownFish = fish.Id;
        DrawIcon(fish.Icon, 48);
        ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.PushTextWrapPos(0);
        ImGui.TextDisabled($"{KindLabel(fish.Kind)} · Patch {fish.Patch}{(fish.BigFish ? " · Big fish" : "")}");
        using (Plugin.Theme.PushHeading())
            ImGui.TextWrapped(fish.Name);
        ImGui.PopTextWrapPos();
        if (fishing.IsCaught(fish.Id))
            ImGui.TextColored(Collected, "Caught");
        else
            ImGui.TextDisabled("Not caught yet");
        ImGui.EndGroup();

        var windows = CachedWindows(fish, now);
        var status = FishingService.Status(fish, windows, now);
        ImGui.AlignTextToFramePadding();
        using (Plugin.Theme.PushHeading())
            DrawStatus(status, now);
        if (status.State is FishState.Open or FishState.Upcoming)
            DrawAlertButtons(fish);
        ImGui.SameLine();
        WebsiteButton($"fish{fish.Id}", $"{SiteBaseUrl()}/fishing/{Slugify(fish.Name)}-{fish.Id}");

        DrawFishSpots(fish);

        ImGui.Separator();
        ImGui.TextUnformatted("How to catch it");
        DrawBaitChain(fish);
        var steps = fishing.CatchSteps(fish);
        if (steps.Count == 0)
            ImGui.TextDisabled("No catch details recorded yet.");
        for (var i = 0; i < steps.Count; i++)
            ImGui.TextWrapped($"{i + 1}. {steps[i]}");

        var facts = FishFacts(fish).ToList();
        if (facts.Count > 0 && ImGui.BeginTable("FishFacts", 2))
        {
            foreach (var (label, value) in facts)
            {
                ImGui.TableNextColumn();
                ImGui.TextDisabled(label);
                ImGui.TextWrapped(value);
            }
            ImGui.EndTable();
        }

        if (windows is { Count: > 0 })
        {
            ImGui.Separator();
            ImGui.TextUnformatted("Next windows (your time)");
            if (ImGui.BeginTable("FishWindows", 3, ImGuiTableFlags.BordersInnerH))
            {
                foreach (var w in windows.Where(w => w.End > now))
                {
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{DateTimeOffset.FromUnixTimeMilliseconds(w.Start).LocalDateTime:ddd HH:mm}");
                    ImGui.TableNextColumn();
                    if (w.Start <= now)
                        ImGui.TextColored(OpenColor, $"open, {Eorzea.FormatCountdown(w.End - now)} left");
                    else
                        ImGui.TextUnformatted($"in {Eorzea.FormatCountdown(w.Start - now)}");
                    ImGui.TableNextColumn();
                    ImGui.TextDisabled($"lasts {Eorzea.FormatCountdown(w.End - w.Start)}");
                }
                ImGui.EndTable();
            }
        }

        if (!string.IsNullOrEmpty(fish.Description))
        {
            ImGui.Separator();
            ImGui.PushStyleColor(ImGuiCol.Text, Muted);
            ImGui.TextWrapped(fish.Description);
            ImGui.PopStyleColor();
        }
    }

    private static void WebsiteButton(string id, string url)
    {
        if (ImGuiComponents.IconButton($"web{id}", FontAwesomeIcon.Globe))
            Util.OpenLink(url);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Open on Eorzean Ledger");
    }

    // Bell: alert some real minutes before the window opens. Clock: copy the in-game /alarm macro.
    private void DrawAlertButtons(FishInfo fish)
    {
        var lead = FishAlertService.LeadMinutes(fish.Id);
        ImGui.SameLine();
        if (lead != null)
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.Accent);
        var bell = ImGuiComponents.IconButton($"bell{fish.Id}", lead != null ? FontAwesomeIcon.Bell : FontAwesomeIcon.BellSlash);
        if (lead != null)
            ImGui.PopStyleColor();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(lead is { } m ? $"Notifying {m} min before it opens" : "Notify me");
        if (bell)
            ImGui.OpenPopup($"FishAlert{fish.Id}");
        if (ImGui.BeginPopup($"FishAlert{fish.Id}"))
        {
            ImGui.TextUnformatted("Notify me before the window opens");
            foreach (var minutes in FishAlertService.Presets)
                if (ImGui.Selectable($"{minutes} min before", lead == minutes))
                    FishAlertService.Set(fish.Id, minutes);
            if (lead != null && ImGui.Selectable("Turn off"))
                FishAlertService.Set(fish.Id, null);
            ImGui.Separator();
            if (ImGui.SmallButton("Test"))
                fishAlerts.Test(fish);
            ImGui.TextDisabled("Chat message with a map link, a sound and a toast.");
            ImGui.EndPopup();
        }

        ImGui.SameLine();
        var macro = $"/alarm \"{(fish.Name.Length > 20 ? fish.Name[..20] : fish.Name)}\" et rp {Eorzea.FormatHour(fish.Conditions.StartHour ?? 0).Replace(":", "")} 1";
        if (ImGuiComponents.IconButton($"alarm{fish.Id}", FontAwesomeIcon.Clock))
            RunChatCommand(macro);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"Set an in-game alarm:\n{macro}");
    }

    // Runs a command we built ourselves as if typed into the chat box.
    private static unsafe void RunChatCommand(string command)
    {
        var text = FFXIVClientStructs.FFXIV.Client.System.String.Utf8String.FromString(command);
        try
        {
            FFXIVClientStructs.FFXIV.Client.UI.Shell.RaptureShellModule.Instance()->ExecuteCommandInner(text, FFXIVClientStructs.FFXIV.Client.UI.UIModule.Instance());
        }
        finally
        {
            text->Dtor(true);
        }
    }

    private List<FishWindow>? CachedWindows(FishInfo fish, long now)
    {
        var minute = now / 60_000;
        if (windowCache.Fish != fish.Id || windowCache.Minute != minute)
            windowCache = (fish.Id, minute, fishing.Windows(fish, now, 5));
        return windowCache.Windows;
    }

    private void DrawFishSpots(FishInfo fish)
    {
        var spots = fish.SpotIds.Select(id => fishing.Spots.GetValueOrDefault(id)).OfType<FishingSpotInfo>().ToList();
        if (spots.Count == 0)
            return;
        selectedSpot = Math.Clamp(selectedSpot, 0, spots.Count - 1);
        var spot = spots[selectedSpot];
        ImGui.TextDisabled(spots.Count > 1 ? $"Where ({spots.Count} spots)" : "Where");
        if (spots.Count > 1)
        {
            ImGui.SetNextItemWidth(-1);
            var labels = spots.Select(s => fishing.SpotLabel(s.Id)).ToArray();
            if (ImGui.Combo("##FishSpot", ref selectedSpot, labels, labels.Length))
                fishing.OpenSpotMap(spots[selectedSpot]);
        }
        else
        {
            ImGui.TextWrapped(fishing.SpotLabel(spot.Id));
        }
        if (!fishing.CanFlag(spot))
            return;
        if (ImGui.SmallButton($"Map flag##spot{spot.Id}"))
            fishing.OpenSpotMap(spot);
        ImGui.SameLine();
        ImGui.TextDisabled($"X {spot.MapX:0.0}, Y {spot.MapY:0.0}");
    }

    private void DrawBaitChain(FishInfo fish)
    {
        var c = fish.Conditions;
        if (c.BaitChain.Length == 0)
            return;
        var first = true;
        void Separator(string text)
        {
            Flow(first, ImGui.CalcTextSize(text).X);
            ImGui.TextDisabled(text);
        }
        for (var i = 0; i < c.BaitChain.Length; i++)
        {
            if (i > 0)
                Separator("->");
            DrawItemLink(c.BaitChain[i], ref first);
            if (i > 0)
                continue;
            foreach (var alt in c.AltBaits ?? [])
            {
                Separator("or");
                DrawItemLink(alt, ref first);
            }
        }
        Separator("->");
        var target = $"{fish.Name} {FishingService.TugMarks.GetValueOrDefault(c.Tug ?? "", "")}";
        Flow(first, 24 + ImGui.GetStyle().ItemSpacing.X + ImGui.CalcTextSize(target).X);
        DrawIcon(fish.Icon, 24);
        ImGui.SameLine();
        ImGui.TextUnformatted(target);
    }

    // A bait opens its sources; a mooched fish opens that fish.
    private void DrawItemLink(int id, ref bool first)
    {
        var name = fishing.ItemName(id);
        Flow(first, 24 + ImGui.GetStyle().ItemSpacing.X + ButtonWidth(name));
        first = false;
        DrawIcon(fishing.ItemIcon(id), 24);
        ImGui.SameLine();
        if (!ImGui.SmallButton($"{name}##item{id}"))
            return;
        if (fishing.Fish.TryGetValue(id, out var fish))
            SelectFish(fish, flag: true);
        else
        {
            selectedFish = shownFish;
            selectedBait = id;
        }
    }

    private IEnumerable<(string, string)> FishFacts(FishInfo fish)
    {
        var c = fish.Conditions;
        if (fish.Kind != "ocean")
        {
            yield return ("Eorzea time", Eorzea.HasHourWindow(c) ? $"{Eorzea.FormatHour(c.StartHour ?? 0)}-{Eorzea.FormatHour(c.EndHour ?? 24)}" : "Any time");
            yield return ("Weather", c.Weather is { Length: > 0 } w ? string.Join(", ", w.Select(id => fishing.WeatherNames.GetValueOrDefault(id, $"#{id}"))) : "Any");
        }
        if (c.FishEyes == true)
            yield return ("Fish Eyes works", "Yes");
        if (c.Collectable == true)
            yield return ("Collectable", "Yes");
        if (c.Points is { } points)
            yield return ("Points", points.ToString());
    }

    private static string KindLabel(string kind) => kind switch
    {
        "spearfish" => "Spearfishing",
        "ocean" => "Ocean fishing",
        _ => "Fish",
    };

    private void DrawBaitDetail(FishingBaitInfo bait, long now)
    {
        if (selectedFish is { } back && fishing.Fish.TryGetValue(back, out var backFish))
        {
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.ArrowLeft, $"Back to {backFish.Name}"))
            {
                selectedBait = null;
                return;
            }
            ImGui.Spacing();
        }
        DrawIcon(bait.Icon, 48);
        ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.TextDisabled("Fishing bait");
        using (Plugin.Theme.PushHeading())
            ImGui.TextUnformatted(bait.Name);
        WebsiteButton($"bait{bait.Id}", $"{SiteBaseUrl()}/fishing/bait/{Slugify(bait.Name)}-{bait.Id}");
        ImGui.EndGroup();
        if (!string.IsNullOrEmpty(bait.Description))
            ImGui.TextWrapped(bait.Description);

        ImGui.Separator();
        ImGui.TextUnformatted("Where to get it");
        var sources = bait.Sources;
        var vendors = (sources.VendorIds ?? []).Select(id => fishing.Npcs.GetValueOrDefault(id)).OfType<FishingNpcInfo>().ToList();
        if (sources.Gil is { } gil && vendors.Count > 0)
        {
            DrawIcon(65002, 20);
            ImGui.SameLine();
            ImGui.TextUnformatted($"{gil:N0} gil each. Click a merchant to flag them on the map.");
            foreach (var npc in vendors)
                DrawNpc(npc);
        }
        foreach (var shop in sources.Shops ?? [])
        {
            DrawIcon(shop.CurrencyIcon, 20);
            ImGui.SameLine();
            ImGui.TextUnformatted($"{shop.Amount} × {shop.CurrencyName ?? fishing.ItemName(shop.CurrencyId)} for {shop.Quantity}");
            foreach (var npc in shop.NpcIds.Select(id => fishing.Npcs.GetValueOrDefault(id)).OfType<FishingNpcInfo>())
                DrawNpc(npc);
        }
        foreach (var craft in sources.Crafts ?? [])
        {
            ImGui.TextUnformatted($"Crafted by {Crafters.GetValueOrDefault(craft.Job, craft.Job)} (level {craft.Level}){(craft.Yield > 1 ? $", makes {craft.Yield}" : "")}");
            foreach (var ingredient in craft.Ingredients)
            {
                DrawIcon(ingredient.Icon, 20);
                ImGui.SameLine();
                ImGui.TextUnformatted($"{ingredient.Amount} × {ingredient.Name}");
            }
        }
        if (vendors.Count == 0 && (sources.Shops?.Length ?? 0) == 0 && (sources.Crafts?.Length ?? 0) == 0)
            ImGui.TextDisabled("No source recorded.");

        var catches = fishing.Reference!.Fish.Where(f => FishingService.StartBaits(f.Conditions).Contains(bait.Id)).OrderBy(f => f.Name).ToList();
        if (catches.Count == 0)
            return;
        ImGui.Separator();
        ImGui.TextUnformatted($"Fish caught with this bait ({catches.Count})");
        foreach (var fish in catches)
        {
            DrawIcon(fish.Icon, 20);
            ImGui.SameLine();
            if (ImGui.Selectable($"{fish.Name}##baitfish{fish.Id}"))
                SelectFish(fish, flag: true);
            ImGui.SameLine(ImGui.GetContentRegionAvail().X - 150);
            DrawStatus(fishing.Statuses.GetValueOrDefault(fish.Id), now);
        }
    }

    private void DrawNpc(FishingNpcInfo npc)
    {
        var where = fishing.PlaceName(npc.PlaceId);
        var coords = npc.MapX is { } x && npc.MapY is { } y ? $" (X {x:0.0}, Y {y:0.0})" : "";
        if (ImGui.Selectable($"    {npc.Name}, {where}{coords}##npc{npc.Id}") && !fishing.OpenNpcMap(npc))
            Plugin.ChatGui.PrintError($"[Eorzean Ledger] No map position for {npc.Name}.");
    }
}
