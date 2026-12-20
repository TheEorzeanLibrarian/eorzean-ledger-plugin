using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Utility;
using EorzeanLedger.Services;

namespace EorzeanLedger.Windows;

public partial class MainWindow
{
    private static readonly Dictionary<string, string> ExpansionPatches = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ARR"] = "2.0", ["HW"] = "3.0", ["StB"] = "4.0", ["ShB"] = "5.0", ["EW"] = "6.0", ["DT"] = "7.0",
    };

    private int selectedRelicLine = -1;
    private int selectedRelicStage = -1;
    private Dictionary<uint, uint>? itemIcons;
    private DateTimeOffset? relicsSyncedFrom;

    private void DrawRelicsTab()
    {
        _ = relics.LoadAsync();
        // Pushed achievements update relic stages on the website; pick those up after every achievement sync.
        if (achievementSync.LastSyncedAt != relicsSyncedFrom)
        {
            relicsSyncedFrom = achievementSync.LastSyncedAt;
            _ = relics.ReloadProgressAsync();
        }
        var busy = achievementSync.IsBusy;
        ImGui.BeginDisabled(busy || !Plugin.ClientState.IsLoggedIn);
        if (ImGui.Button(busy ? "Syncing..." : "Sync from achievements"))
            _ = achievementSync.SyncAsync(force: true);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Reads your relic weapon achievements and marks the stages each job has reached.");
        Flow(false, ButtonWidth("Relic Ledger (website)"));
        if (ImGui.Button("Relic Ledger (website)"))
            Util.OpenLink($"{SiteBaseUrl()}/relics");
        ImGui.TextDisabled(achievementSync.Status);
        if (relics.NotAvailable)
            ImGui.TextColored(Warning, "The website doesn't share relic progress with the plugin yet. Your synced steps show here once it updates.");
        if (relics.Error is { } error)
        {
            ImGui.SameLine();
            ImGui.TextColored(Warning, error);
        }

        var lines = relics.Lines.Where(l => !websiteSettings.IsSpoiler(ExpansionPatches.GetValueOrDefault(l.Expansion, "0"))).ToArray();
        if (lines.Length == 0)
        {
            ImGui.TextDisabled("Loading the Relic Ledger...");
            return;
        }
        var line = lines.FirstOrDefault(l => l.Id == selectedRelicLine) ?? lines[0];
        foreach (var l in lines)
        {
            if (l != lines[0])
                Flow(false, ButtonWidth(l.DisplayName));
            ImGui.BeginDisabled(!l.HasData);
            var active = l.Id == line.Id;
            if (active)
                ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
            if (ImGui.Button($"{l.DisplayName}##relicline{l.Id}"))
            {
                selectedRelicLine = l.Id;
                selectedRelicStage = -1;
            }
            if (active)
                ImGui.PopStyleColor();
            ImGui.EndDisabled();
        }

        if (relics.Detail(line.Id) is not { } detail)
        {
            ImGui.TextDisabled("Loading stages...");
            return;
        }
        ImGui.Separator();
        DrawRelicWeapons(line, detail);
        ImGui.Separator();

        var stage = detail.Stages.FirstOrDefault(s => s.Id == selectedRelicStage) ?? detail.Stages.FirstOrDefault();
        if (stage == null)
            return;
        foreach (var s in detail.Stages)
        {
            var label = (relics.StageComplete(s, line.JobCount) ? "✓ " : "") + s.Name;
            if (s != detail.Stages[0])
                Flow(false, ButtonWidth(label));
            var active = s.Id == stage.Id;
            if (active)
                ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
            if (ImGui.SmallButton($"{label}##relicstage{s.Id}"))
                selectedRelicStage = s.Id;
            if (active)
                ImGui.PopStyleColor();
        }
        if (ImGui.BeginChild("RelicStage", Vector2.Zero))
            DrawRelicStage(line, stage);
        ImGui.EndChild();
    }

    // Job rows by stage columns; click a weapon to mark that job's relic as reached that stage, click again to undo.
    private void DrawRelicWeapons(RelicLine line, RelicLineDetail detail)
    {
        var jobs = detail.Weapons.Select(w => w.JobCode).Distinct().ToArray();
        if (jobs.Length == 0)
            return;
        itemIcons ??= Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>().Where(i => i.Icon != 0).ToDictionary(i => i.RowId, i => (uint)i.Icon);
        var size = ImGui.GetTextLineHeightWithSpacing() * 1.2f;
        var height = Math.Min(jobs.Length, 6) * (size + ImGui.GetStyle().CellPadding.Y * 2) + ImGui.GetTextLineHeightWithSpacing() * 1.5f;
        // Equal stage columns; long stage names wrap onto two lines instead of widening their column.
        // Wide enough for the longest single word, so ImGui never has to split a word.
        var longestWord = detail.Stages.SelectMany(s => s.Name.Split(' ')).Max(w => ImGui.CalcTextSize(w).X);
        var column = Math.Max(96 * ImGuiHelpers.GlobalScale, longestWord + ImGui.GetStyle().CellPadding.X * 2);
        height += ImGui.GetTextLineHeightWithSpacing();
        if (!ImGui.BeginTable("RelicWeapons", detail.Stages.Length + 1, ImGuiTableFlags.ScrollY | ImGuiTableFlags.ScrollX | ImGuiTableFlags.RowBg, new Vector2(0, height)))
            return;
        ImGui.TableSetupScrollFreeze(1, 1);
        ImGui.TableSetupColumn("Job", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("WWW").X + ImGui.GetStyle().CellPadding.X * 2);
        foreach (var s in detail.Stages)
            ImGui.TableSetupColumn(s.Name, ImGuiTableColumnFlags.WidthFixed, column);
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        ImGui.TableNextColumn();
        ImGui.TextDisabled("Job");
        foreach (var s in detail.Stages)
        {
            ImGui.TableNextColumn();
            var left = ImGui.GetCursorPosX();
            foreach (var headerLine in WrapWords(s.Name, column))
            {
                ImGui.SetCursorPosX(left + (column - ImGui.CalcTextSize(headerLine).X) / 2);
                ImGui.TextColored(Theme.Accent, headerLine);
            }
        }
        foreach (var job in jobs)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(job);
            var reached = relics.JobStage(line.Id, job);
            foreach (var s in detail.Stages)
            {
                ImGui.TableNextColumn();
                if (detail.Weapons.FirstOrDefault(w => w.JobCode == job && w.StageId == s.Id) is not { } weapon)
                    continue;
                var done = s.StageOrder <= reached;
                var icon = itemIcons.TryGetValue(weapon.ItemId, out var iconId)
                    ? Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty()
                    : null;
                var tint = done ? Vector4.One : new Vector4(1, 1, 1, 0.3f);
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (column - size) / 2);
                if (icon != null)
                    ImGui.Image(icon.Handle, new Vector2(size), Vector2.Zero, Vector2.One, tint);
                else
                    ImGui.Dummy(new Vector2(size));
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip($"{weapon.Name} (i{weapon.ItemLevel})\n{(done ? "Done. Click to undo." : "Click to mark this job as reached.")}");
                    if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                        _ = relics.SetJobStageAsync(line.Id, job, s.StageOrder == reached ? s.StageOrder - 1 : s.StageOrder);
                }
            }
        }
        ImGui.EndTable();
    }

    // Greedy word wrap, so each header line can be centered on its own.
    private static List<string> WrapWords(string text, float width)
    {
        var lines = new List<string>();
        var current = string.Empty;
        foreach (var word in text.Split(' '))
        {
            var candidate = current.Length == 0 ? word : $"{current} {word}";
            if (current.Length > 0 && ImGui.CalcTextSize(candidate).X > width)
            {
                lines.Add(current);
                current = word;
            }
            else
            {
                current = candidate;
            }
        }
        lines.Add(current);
        return lines;
    }

    private void DrawRelicStage(RelicLine line, RelicStage stage)
    {
        ImGui.PushTextWrapPos(0);
        if (stage.ItemLevel is { } ilvl)
            ImGui.TextDisabled($"Item level {ilvl}{(stage.IsOptional ? ", optional" : "")}");
        if (stage.GuideNpc is { } npc)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted($"Quest giver: {npc}, {stage.GuidePlace}");
            if (stage is { TerritoryId: { } territory, MapX: { } x, MapY: { } y })
            {
                ImGui.SameLine();
                if (ImGui.SmallButton($"Map flag##relicguide{stage.Id}"))
                    FishingService.OpenMap(territory, x, y);
                ImGui.SameLine();
                ImGui.TextDisabled($"X {x:0.0}, Y {y:0.0}");
            }
        }

        var steps = stage.Requirements.Where(r => r.Kind == "info").ToArray();
        if (steps.Length > 0)
        {
            ImGui.Spacing();
            ImGui.TextColored(Theme.Accent, "Steps");
            foreach (var r in steps)
                DrawRelicStep(line, r);
        }

        var items = stage.Requirements.Where(r => r.Kind == "shared").ToArray();
        if (items.Length > 0)
        {
            ImGui.Spacing();
            ImGui.TextColored(Theme.Accent, "Materials");
            foreach (var r in items)
                DrawRelicItem(line, r);
        }
        ImGui.PopTextWrapPos();
    }

    private void DrawRelicStep(RelicLine line, RelicRequirement r)
    {
        var target = RelicService.Target(r, line.JobCount);
        var count = relics.Count(r.Id);
        if (target <= r.PerRelicCount)
        {
            var done = count >= target;
            if (ImGui.Checkbox($"##relicstep{r.Id}", ref done))
                _ = relics.SetCountAsync(r.Id, done ? target : 0);
            ImGui.SameLine();
        }
        else
        {
            ImGui.TextDisabled($"{Math.Min(count, target)}/{target}");
            ImGui.SameLine();
        }
        ImGui.TextWrapped(r.Description);
        if (r.Note is { } note)
            ImGui.TextDisabled(note);
    }

    private void DrawRelicItem(RelicLine line, RelicRequirement r)
    {
        var target = RelicService.Target(r, line.JobCount);
        var count = relics.Count(r.Id);
        itemIcons ??= Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>().Where(i => i.Icon != 0).ToDictionary(i => i.RowId, i => (uint)i.Icon);
        var size = ImGui.GetFrameHeight();
        if (r.ItemId is { } itemId && itemIcons.TryGetValue(itemId, out var iconId))
            ImGui.Image(Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty().Handle, new Vector2(size));
        else
            ImGui.Dummy(new Vector2(size));
        ImGui.SameLine();
        ImGui.SetNextItemWidth(90 * ImGuiHelpers.GlobalScale);
        var value = count;
        if (ImGui.InputInt($"##relicitem{r.Id}", ref value) && value != count)
            _ = relics.SetCountAsync(r.Id, Math.Clamp(value, 0, target));
        ImGui.SameLine();
        var text = $"/ {target}  {r.Description}" + (r.CurrencyCost is { } cost && r.CurrencyName is { } currency ? $" ({cost:N0} {currency} each)" : "");
        if (count >= target)
            ImGui.TextColored(Collected, text);
        else
            ImGui.TextUnformatted(text);
    }
}
