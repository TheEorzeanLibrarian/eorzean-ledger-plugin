using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using EorzeanLedger.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;

namespace EorzeanLedger.Windows;

public partial class MainWindow
{
    // Labels for the website's achievement tags (scripts/import-achievement-guides.mjs TOPICS).
    private static readonly Dictionary<string, string> AchievementTags = new()
    {
        ["fishing"] = "Fishing", ["ocean_fishing"] = "Ocean fishing", ["mining"] = "Mining", ["botany"] = "Botany",
        ["gathering"] = "Gathering", ["crafting"] = "Crafting", ["dungeon"] = "Dungeons", ["trial"] = "Trials",
        ["raid"] = "Raids", ["deep_dungeon"] = "Deep dungeons", ["pvp"] = "PvP", ["hunt"] = "The Hunt",
        ["treasure_hunt"] = "Treasure hunts", ["fate"] = "FATEs", ["gold_saucer"] = "Gold Saucer",
        ["triple_triad"] = "Triple Triad", ["field_operations"] = "Field operations", ["island_sanctuary"] = "Island Sanctuary",
        ["allied_society"] = "Allied societies", ["levequest"] = "Levequests", ["main_scenario"] = "Main scenario",
        ["job_quest"] = "Job quests", ["seasonal_event"] = "Seasonal events", ["relic"] = "Relic weapons",
        ["exploration"] = "Exploration", ["aether_currents"] = "Aether currents", ["grand_company"] = "Grand Company",
        ["blue_mage"] = "Blue mage", ["chocobo"] = "Chocobo", ["mount"] = "Mounts", ["minion"] = "Minions",
        ["housing"] = "Housing", ["glamour"] = "Glamour",
    };

    private static readonly Dictionary<string, string> GuideKinds = new()
    {
        ["quest"] = "Quest", ["allied_society"] = "Allied society quests", ["gathering"] = "Gathering spot",
        ["exploration"] = "Explore", ["aether_currents"] = "Aether currents", ["zone"] = "Zone", ["duty"] = "Duty",
    };

    private static readonly string[] Expansions = ["A Realm Reborn", "Heavensward", "Stormblood", "Shadowbringers", "Endwalker", "Dawntrail"];

    private int achievementFilter = 1; // 0 all, 1 missing, 2 completed
    private string achievementSearch = string.Empty;
    private bool achievementsWithMapOnly;
    private int selectedCategory = -1;
    private AchievementInfo[]? indexedAchievements;
    private Dictionary<uint, string> achievementIndex = [];
    private Dictionary<uint, AchievementInfo> achievementsById = [];
    private Dictionary<uint, uint>? achievementIcons;

    private static string TagLabel(string tag) => AchievementTags.GetValueOrDefault(tag, tag);

    private static string Expansion(string patch) =>
        int.TryParse(patch.Split('.')[0], out var major) && major >= 2 && major - 2 < Expansions.Length ? Expansions[major - 2] : string.Empty;

    private static string Where(AchievementInfo a) => string.Join(" · ", new[] { a.GuideName, a.GuidePlace }.Where(s => !string.IsNullOrEmpty(s)));

    // One lowercased blob per achievement: names, category, tags, where it's done and its expansion.
    private void IndexAchievements(AchievementInfo[] all)
    {
        if (ReferenceEquals(indexedAchievements, all))
            return;
        var categories = achievementSync.Types.SelectMany(t => t.Categories.Select(c => (c.Id, Name: $"{t.Name} {c.Name}"))).ToDictionary(c => c.Id, c => c.Name);
        achievementIndex = all.ToDictionary(a => a.Id, a => string.Join(' ', new[]
        {
            a.Name, a.Description, categories.GetValueOrDefault(a.CategoryId), a.GuideName, a.GuidePlace,
            a.GuideKind is { } kind ? GuideKinds.GetValueOrDefault(kind) : null, Expansion(a.Patch),
        }.Concat((a.Tags ?? []).SelectMany(t => new[] { t.Replace('_', ' '), TagLabel(t) })).Where(s => !string.IsNullOrEmpty(s))).ToLowerInvariant());
        achievementsById = all.ToDictionary(a => a.Id);
        indexedAchievements = all;
    }

    // Every token must appear in the index; a patch token ("2.0") must equal the patch.
    private bool MatchesSearch(AchievementInfo a, string[] tokens) =>
        tokens.All(token => token.Length > 0 && char.IsDigit(token[0]) && token.Contains('.')
            ? a.Patch == token
            : achievementIndex.GetValueOrDefault(a.Id, string.Empty).Contains(token, StringComparison.Ordinal));

    private void DrawAchievementsTab()
    {
        var busy = achievementSync.IsBusy;
        ImGui.BeginDisabled(busy || !Plugin.ClientState.IsLoggedIn);
        if (ImGui.Button(busy ? "Syncing..." : "Sync now##Achievements"))
            _ = achievementSync.SyncAsync(force: true);
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.TextWrapped(achievementSync.Status);
        if (achievementSync.LastSyncedAt is { } synced)
            ImGui.TextDisabled($"Last synced to the website: {synced.LocalDateTime:g}");

        var all = achievementSync.Achievements;
        if (achievementSync.NotAvailable || all.Length == 0)
            return;
        IndexAchievements(all);

        var done = achievementSync.CompletedIds;
        var completed = all.Where(a => done.Contains(a.Id)).ToArray();
        var totalPoints = all.Sum(a => a.Points);
        var earnedPoints = completed.Sum(a => a.Points);
        ImGui.ProgressBar((float)completed.Length / all.Length, new Vector2(-1, 0),
            $"{completed.Length} / {all.Length} achievements, {earnedPoints} / {totalPoints} points");

        ImGui.RadioButton("Missing##Ach", ref achievementFilter, 1);
        ImGui.SameLine();
        ImGui.RadioButton("Completed##Ach", ref achievementFilter, 2);
        ImGui.SameLine();
        ImGui.RadioButton("All##Ach", ref achievementFilter, 0);
        ImGui.SameLine();
        ImGui.Checkbox("On the map##Ach", ref achievementsWithMapOnly);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##AchievementSearch", "Search: fishing La Noscea, Zodiac, Stormblood, 2.0...", ref achievementSearch, 100);

        if (ImGui.BeginChild("AchievementCategories", new Vector2(220, 0), true))
        {
            foreach (var type in achievementSync.Types)
            {
                if (!ImGui.TreeNode($"{type.Name}##type{type.Id}"))
                    continue;
                foreach (var category in type.Categories)
                {
                    var inCategory = all.Where(a => a.CategoryId == category.Id).ToArray();
                    var label = $"{category.Name} ({inCategory.Count(a => done.Contains(a.Id))}/{inCategory.Length})##cat{category.Id}";
                    if (ImGui.Selectable(label, selectedCategory == category.Id))
                    {
                        selectedCategory = category.Id;
                        achievementSearch = string.Empty;
                    }
                }
                ImGui.TreePop();
            }
        }
        ImGui.EndChild();
        ImGui.SameLine();

        var tokens = achievementSearch.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var searching = tokens.Length > 0;
        if (!searching && selectedCategory < 0 && !achievementsWithMapOnly)
        {
            ImGui.TextWrapped("Pick a category on the left, or search: try a topic (fishing, FATEs, Gold Saucer), a zone, a job, an expansion or a patch.");
            return;
        }

        var shown = all
            .Where(a => done.Contains(a.Id) || !websiteSettings.IsSpoiler(a.Patch))
            .Where(a => searching ? MatchesSearch(a, tokens) : selectedCategory < 0 || a.CategoryId == selectedCategory)
            .Where(a => !achievementsWithMapOnly || a.TerritoryId != null)
            .Where(a => achievementFilter switch
            {
                1 => !done.Contains(a.Id),
                2 => done.Contains(a.Id),
                _ => true,
            });

        DrawAchievementTable(shown.ToList(), done);
    }

    private void DrawAchievementTable(List<AchievementInfo> shown, HashSet<uint> done)
    {
        achievementIcons ??= Plugin.DataManager.GetExcelSheet<Achievement>().ToDictionary(row => row.RowId, row => (uint)row.Icon);
        var rowHeight = ImGui.GetTextLineHeightWithSpacing() * 1.5f;

        if (!ImGui.BeginTable("Achievements", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Sortable | ImGuiTableFlags.SortTristate))
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("##Icon", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoSort, rowHeight);
        ImGui.TableSetupColumn("Achievement", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Points", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.PreferSortDescending);
        ImGui.TableSetupColumn("Patch", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.PreferSortDescending);
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthStretch | ImGuiTableColumnFlags.NoSort);
        ImGui.TableHeadersRow();
        SortAchievements(shown);

        foreach (var a in shown)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var top = ImGui.GetCursorScreenPos().Y;
            var icon = AchievementIcon(a.Id);
            if (icon != null)
                ImGui.Image(icon.Handle, new Vector2(rowHeight));
            else
                ImGui.Dummy(new Vector2(rowHeight));
            var bottom = ImGui.GetItemRectMax().Y;
            ImGui.TableNextColumn();
            var isDone = done.Contains(a.Id);
            if (isDone)
                ImGui.TextColored(Collected, a.Name);
            else
                ImGui.TextUnformatted(a.Name);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(a.Points.ToString());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(a.Patch);
            ImGui.TableNextColumn();
            ImGui.TextWrapped(a.GuidePlace ?? a.GuideName ?? string.Empty);
            bottom = Math.Max(bottom, ImGui.GetItemRectMax().Y);

            if (!RowHover(top, bottom, false))
                continue;
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                OpenAchievementMap(a);
            DrawAchievementTooltip(a, icon, isDone);
        }
        ImGui.EndTable();
    }

    private static void SortAchievements(List<AchievementInfo> shown)
    {
        var specs = ImGui.TableGetSortSpecs();
        if (specs.SpecsCount == 0)
            return;
        var spec = specs.Specs;
        var sign = spec.SortDirection == ImGuiSortDirection.Descending ? -1 : 1;
        Comparison<AchievementInfo> compare = spec.ColumnIndex switch
        {
            2 => (x, y) => x.Points.CompareTo(y.Points),
            3 => (x, y) => PatchRank(x.Patch).CompareTo(PatchRank(y.Patch)),
            _ => (x, y) => string.Compare(x.Name, y.Name, StringComparison.CurrentCulture),
        };
        shown.Sort((x, y) => sign * compare(x, y));
    }

    // "6.5" < "6.55": the minor part compares as two digits, like the website.
    private static int PatchRank(string patch)
    {
        var parts = patch.Split('.');
        var major = int.TryParse(parts[0], out var m) ? m : 0;
        var minor = parts.Length > 1 && int.TryParse(parts[1].PadRight(2, '0')[..2], out var n) ? n : 0;
        return major * 100 + minor;
    }

    private void DrawAchievementTooltip(AchievementInfo a, Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? icon, bool isDone)
    {
        ImGui.BeginTooltip();
        if (icon != null)
        {
            ImGui.Image(icon.Handle, new Vector2(64));
            ImGui.SameLine();
        }
        ImGui.BeginGroup();
        ImGui.TextColored(isDone ? Collected : Theme.Rule, a.Name);
        var category = achievementSync.Types.SelectMany(t => t.Categories.Select(c => (c.Id, Name: $"{t.Name} › {c.Name}"))).FirstOrDefault(c => c.Id == a.CategoryId).Name;
        ImGui.TextDisabled($"{a.Points} points · Patch {a.Patch}{(category != null ? $" · {category}" : string.Empty)}");
        ImGui.EndGroup();

        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 28);
        ImGui.Separator();
        ImGui.TextUnformatted(a.Description);
        if (a.GuideKind is { } kind)
        {
            ImGui.Spacing();
            var coords = a.MapX is { } x && a.MapY is { } y ? $" (X {x:0.0}, Y {y:0.0})" : string.Empty;
            ImGui.TextUnformatted($"{GuideKinds.GetValueOrDefault(kind, kind)}: {Where(a)}{coords}");
        }
        if (a.Tags is { Length: > 0 } tags)
            ImGui.TextDisabled(string.Join(", ", tags.Select(TagLabel)));
        var related = (a.RelatedIds ?? []).Select(id => achievementsById.GetValueOrDefault(id)).OfType<AchievementInfo>().Select(r => r.Name).ToArray();
        if (related.Length > 0)
            ImGui.TextDisabled($"Related: {string.Join(", ", related)}");
        ImGui.Spacing();
        ImGui.TextDisabled(a.TerritoryId == null
            ? "No map location for this one."
            : a.MapX != null ? "Click to flag it on the map." : "Click to open the zone map.");
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? AchievementIcon(uint id) =>
        achievementIcons != null && achievementIcons.TryGetValue(id, out var iconId) && iconId != 0
            ? Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty()
            : null;

    private static unsafe void OpenAchievementMap(AchievementInfo a)
    {
        if (a.TerritoryId is not { } territoryId)
            return;
        if (a.MapX is { } x && a.MapY is { } y)
        {
            FishingService.OpenMap(territoryId, x, y);
            return;
        }
        var territory = Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoryId);
        if (territory is { } row && row.Map.RowId != 0)
            AgentMap.Instance()->OpenMapByMapId(row.Map.RowId);
    }
}
