using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using Dalamud.Interface.Utility;
using Dalamud.Utility;
using EorzeanLedger.Services;

namespace EorzeanLedger.Windows;

public partial class MainWindow : Window, IDisposable
{
    private static Vector4 Warning => Theme.Bad;
    private static Vector4 Collected => Theme.Good;

    private readonly Plugin plugin;
    private readonly DutyTrackingService dutyTrackingService;
    private readonly ApiClient apiClient;
    private readonly MountSyncService mountSync;
    private readonly AchievementSyncService achievementSync;
    private readonly MsqSyncService msqSync;
    private readonly WebsiteSettingsService websiteSettings;
    private readonly FishSyncService fishSync;
    private readonly BeastmasterSyncService beastmasterSync;
    private readonly BiteTimerService biteTimer;
    private readonly FishingService fishing;
    private readonly FishAlertService fishAlerts;

    private ApiResult<PluginMentorResponse>? mentor;
    private bool mentorLoading;
    private int mountFilter = 1; // 0 all, 1 missing, 2 collected
    private string mountSearch = string.Empty;
    private Dictionary<uint, uint>? mountIcons;
    private int achievementFilter = 1; // 0 all, 1 missing, 2 completed
    private string achievementSearch = string.Empty;
    private int selectedCategory = -1;
    private string? requestedTab;

    public MainWindow(Plugin plugin, DutyTrackingService dutyTrackingService, ApiClient apiClient, MountSyncService mountSync, AchievementSyncService achievementSync, MsqSyncService msqSync, WebsiteSettingsService websiteSettings, FishSyncService fishSync, BeastmasterSyncService beastmasterSync, BiteTimerService biteTimer, FishingService fishing, FishAlertService fishAlerts)
        : base("Eorzean Ledger###EorzeanLedgerMain")
    {
        this.plugin = plugin;
        this.dutyTrackingService = dutyTrackingService;
        this.apiClient = apiClient;
        this.mountSync = mountSync;
        this.achievementSync = achievementSync;
        this.msqSync = msqSync;
        this.websiteSettings = websiteSettings;
        this.fishSync = fishSync;
        this.beastmasterSync = beastmasterSync;
        this.biteTimer = biteTimer;
        this.fishing = fishing;
        this.fishAlerts = fishAlerts;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(420, 300),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public void Dispose() { }

    private IDisposable? themeScope;

    public override void PreDraw() => themeScope = Plugin.Theme.Push();

    public override void PostDraw()
    {
        themeScope?.Dispose();
        themeScope = null;
    }

    public override void OnOpen()
    {
        if (string.IsNullOrEmpty(Plugin.Configuration.PluginToken))
            return;
        LoadMentor();
        if (mountSync.Mounts.Length == 0)
            _ = mountSync.RefreshAsync();
        if (achievementSync.Achievements.Length == 0)
            _ = achievementSync.RefreshAsync();
        if (msqSync.Quests.Length == 0)
            _ = msqSync.RefreshAsync();
        _ = websiteSettings.LoadAsync();
    }

    private static readonly (string Name, FontAwesomeIcon Icon)[] Sections =
    [
        ("General", FontAwesomeIcon.Home), ("Mentor", FontAwesomeIcon.UserGraduate), ("Mounts", FontAwesomeIcon.Horse),
        ("Achievements", FontAwesomeIcon.Trophy), ("Scenario", FontAwesomeIcon.BookOpen), ("Fishing", FontAwesomeIcon.Fish),
        ("Beastmaster", FontAwesomeIcon.Paw),
    ];

    // Below this content width the navigation shrinks to icons on its own.
    private const float NarrowWidth = 640;
    private string section = "General";

    public override void Draw()
    {
        using var content = Plugin.Theme.PushContent();
        DrawHeader();
        if (requestedTab != null)
        {
            section = requestedTab;
            requestedTab = null;
        }

        var scale = ImGuiHelpers.GlobalScale;
        var narrow = ImGui.GetContentRegionAvail().X < NarrowWidth * scale;
        var compact = narrow || Plugin.Configuration.CompactNav;
        if (ImGui.BeginChild("Nav", new Vector2((compact ? 44 : 150) * scale, 0)))
        {
            if (!narrow)
                DrawNavToggle(compact);
            foreach (var (name, icon) in Sections)
                DrawNavItem(name, icon, compact);
        }
        ImGui.EndChild();
        ImGui.SameLine();
        if (ImGui.BeginChild("Section", Vector2.Zero))
        {
            using (Plugin.Theme.PushHeading())
                ImGui.TextColored(Theme.Accent, section);
            switch (section)
            {
                case "General": DrawGeneralTab(); break;
                case "Mentor": DrawMentorTab(); break;
                case "Mounts": DrawMountsTab(); break;
                case "Achievements": DrawAchievementsTab(); break;
                case "Scenario": DrawMsqTab(); break;
                case "Fishing": DrawFishingTab(); break;
                case "Beastmaster": DrawBeastmasterTab(); break;
            }
        }
        ImGui.EndChild();
    }

    private void DrawHeader()
    {
        using (Plugin.Theme.PushTitle())
            ImGui.TextColored(Theme.Accent, "Eorzean Ledger");
        var linked = Plugin.Configuration.LinkedCharacterName;
        var who = string.IsNullOrEmpty(linked) ? "Not connected yet" : linked;
        var settingsWidth = ImGui.CalcTextSize("Settings").X + ImGui.GetStyle().FramePadding.X * 2;
        ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - ImGui.CalcTextSize(who).X - settingsWidth - ImGui.GetStyle().ItemSpacing.X);
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(who);
        ImGui.SameLine();
        if (ImGui.Button("Settings"))
            plugin.ToggleConfigUi();

        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.GetWindowDrawList().AddLine(start, start + new Vector2(width, 0), ImGui.GetColorU32(Theme.Rule), 1.5f);
        ImGui.Dummy(new Vector2(0, 4));
    }

    // Book-style navigation: the active section gets a gilt bar and a tinted row.
    private static void DrawNavToggle(bool compact)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
        using (Plugin.PluginInterface.UiBuilder.IconFontHandle.Push())
        {
            var icon = compact ? FontAwesomeIcon.AngleDoubleRight : FontAwesomeIcon.AngleDoubleLeft;
            if (ImGui.Selectable($"  {icon.ToIconString()}##navtoggle", false, ImGuiSelectableFlags.None, new Vector2(0, ImGui.GetTextLineHeight() * 1.6f)))
                ToggleCompactNav();
        }
        ImGui.PopStyleColor();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(compact ? "Show section names" : "Collapse to icons");
    }

    private static void ToggleCompactNav()
    {
        Plugin.Configuration.CompactNav = !Plugin.Configuration.CompactNav;
        Plugin.Configuration.Save();
    }

    private void DrawNavItem(string name, FontAwesomeIcon icon, bool compact)
    {
        var active = section == name;
        var height = ImGui.GetTextLineHeight() * 1.9f;
        var pos = ImGui.GetCursorScreenPos();
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(compact ? 0.5f : 0, 0.5f));
        if (!active)
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
        bool clicked;
        if (compact)
        {
            using (Plugin.PluginInterface.UiBuilder.IconFontHandle.Push())
                clicked = ImGui.Selectable($"{icon.ToIconString()}##nav{name}", active, ImGuiSelectableFlags.None, new Vector2(0, height));
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(name);
        }
        else
        {
            clicked = ImGui.Selectable($"   {name}##nav", active, ImGuiSelectableFlags.None, new Vector2(0, height));
        }
        if (clicked)
            section = name;
        if (!active)
            ImGui.PopStyleColor();
        ImGui.PopStyleVar();
        if (active)
            ImGui.GetWindowDrawList().AddRectFilled(pos, pos + new Vector2(3 * ImGuiHelpers.GlobalScale, height), ImGui.GetColorU32(Theme.Rule));
    }

    /// <summary>Opens the window on the named section (one of the navigation labels).</summary>
    public void OpenTab(string tab)
    {
        requestedTab = tab;
        IsOpen = true;
    }

    private void LoadMentor()
    {
        if (mentorLoading)
            return;
        mentorLoading = true;
        _ = apiClient.GetMentorAsync().ContinueWith(t =>
        {
            mentor = t.Result;
            mentorLoading = false;
        });
    }

    private void DrawMentorTab()
    {
        if (dutyTrackingService.IsTracking)
        {
            ImGui.TextUnformatted($"Duty: {dutyTrackingService.CurrentDutyName}");
            ImGui.TextUnformatted($"Category: {dutyTrackingService.CurrentCategory}");
            ImGui.TextUnformatted($"Job: {dutyTrackingService.CurrentJob ?? "Unknown"}");
            ImGui.TextUnformatted($"Duration: {dutyTrackingService.CurrentDurationSeconds}s");
        }
        else
        {
            ImGui.TextUnformatted($"Status: {dutyTrackingService.CurrentStatus}");
        }

        var pending = apiClient.PendingCount;
        if (pending > 0)
            ImGui.TextColored(Warning, $"{pending} run(s) waiting to be resubmitted.");

        ImGui.Separator();
        if (ImGui.Button(mentorLoading ? "Loading..." : "Refresh") && !mentorLoading)
            LoadMentor();

        if (mentor == null)
            return;
        if (mentor.NotAvailable)
        {
            ImGui.TextWrapped("The website doesn't share Mentor Ledger stats with the plugin yet.");
            return;
        }
        if (mentor.Error != null || mentor.Value == null)
        {
            ImGui.TextColored(Warning, $"Couldn't load stats: {mentor.Error}");
            return;
        }

        var m = mentor.Value;
        if (m.ProfileUrl != null && ImGui.SmallButton("Open profile on Eorzean Ledger"))
            Dalamud.Utility.Util.OpenLink(m.ProfileUrl);
        ImGui.TextUnformatted($"Total clears: {m.TotalClears}");
        if (m.BaselineClears is { } baseline)
            ImGui.TextUnformatted($"  of which imported baseline: {baseline}");
        ImGui.TextUnformatted($"Commendations: {m.CommendationsTotal}");
        foreach (var (category, count) in m.ClearsByCategory.OrderByDescending(kv => kv.Value))
            ImGui.BulletText($"{category}: {count}");

        if (m.RecentRuns.Length == 0)
            return;
        ImGui.Spacing();
        ImGui.TextUnformatted("Recent runs");
        if (!ImGui.BeginTable("MentorRecentRuns", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY))
            return;
        ImGui.TableSetupColumn("Date");
        ImGui.TableSetupColumn("Duty");
        ImGui.TableSetupColumn("Job");
        ImGui.TableSetupColumn("Time");
        ImGui.TableSetupColumn("Result");
        ImGui.TableHeadersRow();
        foreach (var run in m.RecentRuns)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(run.CreatedAt.LocalDateTime.ToString("g"));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(run.DutyName);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(run.Job ?? "-");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(run.DurationMinutes is { } min ? $"{min}:{run.DurationSeconds ?? 0:00}" : "-");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(run.Status == "Cleared" ? $"Cleared, {run.Commendations} comm." : run.Status);
        }
        ImGui.EndTable();
    }

    private void DrawMountsTab()
    {
        var busy = mountSync.IsBusy;
        ImGui.BeginDisabled(busy || !Plugin.ClientState.IsLoggedIn);
        if (ImGui.Button(busy ? "Syncing..." : "Sync now"))
            _ = mountSync.SyncAsync(force: true);
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.TextUnformatted(mountSync.Status);
        if (mountSync.LastSyncedAt is { } synced)
            ImGui.TextDisabled($"Last synced to the website: {synced.LocalDateTime:g}");

        var mounts = mountSync.Mounts;
        if (mountSync.NotAvailable || mounts.Length == 0)
            return;

        var collected = mountSync.CollectedIds;
        var owned = mounts.Count(x => collected.Contains(x.Id));
        ImGui.ProgressBar((float)owned / mounts.Length, new Vector2(-1, 0), $"{owned} / {mounts.Length} mounts ({100f * owned / mounts.Length:0.#}%)");

        ImGui.RadioButton("Missing", ref mountFilter, 1);
        ImGui.SameLine();
        ImGui.RadioButton("Collected", ref mountFilter, 2);
        ImGui.SameLine();
        ImGui.RadioButton("All", ref mountFilter, 0);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##MountSearch", "Search name, patch or source", ref mountSearch, 100);

        var hiddenMounts = mounts.Count(x => !collected.Contains(x.Id) && websiteSettings.IsSpoiler(x.Patch));
        if (hiddenMounts > 0)
            ImGui.TextDisabled($"{hiddenMounts} mount(s) from patches past your story progress are hidden to avoid spoilers.");

        var shown = mounts.Where(x => collected.Contains(x.Id) || !websiteSettings.IsSpoiler(x.Patch)).Where(x => mountFilter switch
            {
                1 => !collected.Contains(x.Id),
                2 => collected.Contains(x.Id),
                _ => true,
            })
            .Where(x => mountSearch.Length == 0
                        || x.Name.Contains(mountSearch, StringComparison.OrdinalIgnoreCase)
                        || x.Patch.StartsWith(mountSearch, StringComparison.Ordinal)
                        || x.SourceCategories.Any(s => s.Contains(mountSearch, StringComparison.OrdinalIgnoreCase)));

        mountIcons ??= Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Mount>().ToDictionary(row => row.RowId, row => (uint)row.Icon);
        var rowHeight = ImGui.GetTextLineHeightWithSpacing() * 1.5f;

        if (!ImGui.BeginTable("Mounts", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY))
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("##Icon", ImGuiTableColumnFlags.WidthFixed, rowHeight);
        ImGui.TableSetupColumn("Mount", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Patch", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("Source", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();
        foreach (var mount in shown)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var top = ImGui.GetCursorScreenPos().Y;
            var icon = MountIcon(mount.Id);
            if (icon != null)
                ImGui.Image(icon.Handle, new Vector2(rowHeight));
            else
                ImGui.Dummy(new Vector2(rowHeight));
            var bottom = ImGui.GetItemRectMax().Y;
            ImGui.TableNextColumn();
            var isOwned = collected.Contains(mount.Id);
            if (isOwned)
                ImGui.TextColored(Collected, mount.Name);
            else
                ImGui.TextUnformatted(mount.Name);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(mount.Patch);
            ImGui.TableNextColumn();
            ImGui.TextWrapped(string.Join(", ", mount.SourceCategories));
            bottom = Math.Max(bottom, ImGui.GetItemRectMax().Y);

            if (!RowHover(top, bottom, false))
                continue;
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                Util.OpenLink(MountPageUrl(mount));
            if (isOwned && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                SummonMount(mount.Id);
            ImGui.BeginTooltip();
            if (icon != null)
                ImGui.Image(icon.Handle, new Vector2(80));
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 25);
            ImGui.TextUnformatted(mount.AcquisitionMethod);
            ImGui.TextDisabled(isOwned
                ? "Left-click: open on Eorzean Ledger. Right-click: mount up."
                : "Click to open this mount on Eorzean Ledger.");
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
        ImGui.EndTable();
    }

    private Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? MountIcon(uint mountId) =>
        mountIcons != null && mountIcons.TryGetValue(mountId, out var iconId) && iconId != 0
            ? Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty()
            : null;

    // Same as using the mount from the Mount Guide; the game rejects it where mounting isn't allowed.
    private static unsafe void SummonMount(uint mountId) =>
        FFXIVClientStructs.FFXIV.Client.Game.ActionManager.Instance()->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.Mount, mountId);

    // Same shape as the website's mountPath: /mounts/<slug>-<id>. The site also resolves by id alone.
    private string MountPageUrl(MountInfo mount) => $"{SiteBaseUrl()}/mounts/{Slugify(mount.Name)}-{mount.Id}";

    // The website and API can sit on different hosts or ports (dev: :6010 vs :6011), so prefer the
    // origin of the profile link the API returns; production serves both from one domain.
    private string SiteBaseUrl()
    {
        if (Uri.TryCreate(mentor?.Value?.ProfileUrl, UriKind.Absolute, out var profile))
            return profile.GetLeftPart(UriPartial.Authority);
        var api = Plugin.Configuration.ApiBaseUrl.TrimEnd('/');
        return api.EndsWith("/api", StringComparison.Ordinal) ? api[..^4] : api;
    }

    private static string Slugify(string text)
    {
        var stripped = new string(text.Normalize(NormalizationForm.FormKD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        stripped = stripped.ToLowerInvariant().Replace("&", "and").Replace("'", "").Replace("\u2019", "");
        return Regex.Replace(stripped, "[^a-z0-9]+", "-").Trim('-');
    }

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
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##AchievementSearch", "Search all categories", ref achievementSearch, 100);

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

        var searching = achievementSearch.Length > 0;
        if (!searching && selectedCategory < 0)
        {
            ImGui.TextWrapped("Pick a category on the left, or search.");
            return;
        }

        var shown = all
            .Where(a => done.Contains(a.Id) || !websiteSettings.IsSpoiler(a.Patch))
            .Where(a => searching
                ? a.Name.Contains(achievementSearch, StringComparison.OrdinalIgnoreCase)
                  || a.Description.Contains(achievementSearch, StringComparison.OrdinalIgnoreCase)
                : a.CategoryId == selectedCategory)
            .Where(a => achievementFilter switch
            {
                1 => !done.Contains(a.Id),
                2 => done.Contains(a.Id),
                _ => true,
            });

        if (!ImGui.BeginTable("Achievements", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY))
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Achievement", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Points", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("Patch", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableHeadersRow();
        foreach (var a in shown)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (done.Contains(a.Id))
                ImGui.TextColored(Collected, a.Name);
            else
                ImGui.TextUnformatted(a.Name);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(a.Description);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(a.Points.ToString());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(a.Patch);
        }
        ImGui.EndTable();
    }

    private void DrawMsqTab()
    {
        var busy = msqSync.IsBusy;
        ImGui.BeginDisabled(busy || !Plugin.ClientState.IsLoggedIn);
        if (ImGui.Button(busy ? "Syncing..." : "Sync now##Msq"))
            _ = msqSync.SyncAsync(force: true);
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.TextWrapped(msqSync.Status);
        if (msqSync.LastSyncedAt is { } synced)
            ImGui.TextDisabled($"Last synced to the website: {synced.LocalDateTime:g}");

        var quests = msqSync.Quests;
        if (msqSync.NotAvailable || quests.Length == 0)
            return;

        // Count everything up to the furthest quest, as the website does: the list holds all three
        // starting cities' storylines and a character only ever completes one of them.
        var done = msqSync.CompletedIds;
        var furthest = done.Count > 0
            ? quests.LastOrDefault(q => done.Contains(q.Id))
            : quests.FirstOrDefault(q => q.Id == msqSync.CurrentQuestId);
        var furthestOrder = furthest?.SortOrder ?? 0;
        bool IsDone(MsqQuest q) => q.SortOrder <= furthestOrder;

        var completedCount = quests.Count(IsDone);
        ImGui.ProgressBar((float)completedCount / quests.Length, new Vector2(-1, 0),
            $"{completedCount} / {quests.Length} main scenario quests");
        ImGui.TextUnformatted(furthest == null ? "Not started." : $"Last completed: {furthest.Name} ({furthest.Expansion})");
        var next = quests.FirstOrDefault(q => !IsDone(q));
        ImGui.TextUnformatted(next == null ? "All main scenario quests complete." : $"Next: {next.Name}" + (next.Level is { } lv ? $" (Lv. {lv})" : ""));

        ImGui.Spacing();
        foreach (var expansion in quests.GroupBy(q => q.Expansion))
        {
            var total = expansion.Count();
            var finished = expansion.Count(IsDone);
            ImGui.TextUnformatted(expansion.Key);
            ImGui.SameLine(200);
            ImGui.ProgressBar((float)finished / total, new Vector2(-1, 0), $"{finished} / {total}");
        }
    }

    private static readonly string[] SectionKeys = ["show_mentor", "show_msq", "show_mounts", "show_achievements", "show_relics", "show_beastmaster"];

    private void DrawGeneralTab()
    {
        if (ImGui.Button("Sync everything") && Plugin.ClientState.IsLoggedIn)
        {
            _ = mountSync.SyncAsync(force: true);
            _ = achievementSync.SyncAsync(force: true);
            _ = msqSync.SyncAsync(force: true);
            _ = fishSync.SyncAsync(force: true);
            _ = beastmasterSync.SyncAsync(force: true);
            LoadMentor();
        }
        ImGui.SameLine();
        if (ImGui.Button("Open profile on Eorzean Ledger"))
            Util.OpenLink(websiteSettings.Settings?.ProfileUrl ?? mentor?.Value?.ProfileUrl ?? SiteBaseUrl());

        ImGui.Spacing();
        if (ImGui.BeginTable("Overview", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
        {
            ImGui.TableSetupColumn("Section", ImGuiTableColumnFlags.WidthFixed, 110);
            ImGui.TableSetupColumn("Progress", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthStretch);

            OverviewRow("Mentor", mentor?.Value is { } m ? $"{m.TotalClears} clears, {m.CommendationsTotal} commendations" : null, null,
                mentor?.NotAvailable == true ? "Not supported by the website yet." : mentor?.Error);
            var mounts = mountSync.Mounts;
            OverviewRow("Mounts", mounts.Length > 0 ? $"{mounts.Count(x => mountSync.CollectedIds.Contains(x.Id))} / {mounts.Length}" : null,
                mountSync.LastSyncedAt, mountSync.Status);
            var achievements = achievementSync.Achievements;
            OverviewRow("Achievements", achievements.Length > 0 ? $"{achievements.Count(a => achievementSync.CompletedIds.Contains(a.Id))} / {achievements.Length}" : null,
                achievementSync.LastSyncedAt, achievementSync.Status);
            var quests = msqSync.Quests;
            var furthest = msqSync.CompletedIds.Count > 0
                ? quests.LastOrDefault(q => msqSync.CompletedIds.Contains(q.Id))
                : quests.FirstOrDefault(q => q.Id == msqSync.CurrentQuestId);
            OverviewRow("Scenario", quests.Length > 0 ? $"{furthest?.SortOrder ?? 0} / {quests.Length}" + (furthest != null ? $", {furthest.Name}" : "") : null,
                msqSync.LastSyncedAt, msqSync.Status);
            OverviewRow("Fishing", fishSync.TotalFish > 0 ? $"{fishSync.CaughtFish} / {fishSync.TotalFish} fish, {fishSync.CaughtSpearfish} / {fishSync.TotalSpearfish} spearfish" : null,
                fishSync.LastSyncedAt, fishSync.Status);
            OverviewRow("Beastmaster", $"{beastmasterSync.Beasts.Count(b => beastmasterSync.CapturedIds.Contains(b.Id))} / {beastmasterSync.Beasts.Length}",
                beastmasterSync.LastSyncedAt, beastmasterSync.Status);
            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.TextUnformatted("Website settings");
        if (websiteSettings.NotAvailable)
        {
            ImGui.TextDisabled("The website doesn't share its settings with the plugin yet.");
            return;
        }
        if (websiteSettings.Error != null)
            ImGui.TextColored(Warning, $"Couldn't load settings: {websiteSettings.Error}");
        if (websiteSettings.Settings is not { } settings)
            return;

        ImGui.BeginDisabled(websiteSettings.IsBusy);
        var hideSpoilers = settings.HideSpoilers;
        if (ImGui.Checkbox("Hide spoilers past my story progress", ref hideSpoilers))
            _ = websiteSettings.UpdateAsync(new { hide_spoilers = hideSpoilers });
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Hides mounts, achievements and quests from patches past your furthest main scenario quest, here and on the website. Applies to your whole account.");

        ImGui.Spacing();
        ImGui.TextDisabled("Sections shown on your public profile");
        DrawProfileToggles(settings, SectionKeys);
        ImGui.Spacing();
        ImGui.TextDisabled("Mentor stats shown on your public profile");
        // The website always shows total and cleared runs, so those two aren't toggles.
        DrawProfileToggles(settings, settings.Profile.Keys.Except(SectionKeys).Except(["show_total_runs", "show_cleared_runs"]).ToArray());
        ImGui.EndDisabled();
    }

    private static void OverviewRow(string section, string? progress, DateTimeOffset? lastSynced, string? status)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(section);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(progress ?? "-");
        ImGui.TableNextColumn();
        ImGui.TextWrapped(lastSynced is { } t ? $"Synced {t.LocalDateTime:g}" : status ?? string.Empty);
        if (lastSynced != null && status != null && ImGui.IsItemHovered())
            ImGui.SetTooltip(status);
    }

    private void DrawProfileToggles(PluginSettings settings, string[] keys)
    {
        var column = 0;
        foreach (var key in keys)
        {
            if (!settings.Profile.TryGetValue(key, out var value))
                continue;
            if (column++ % 2 == 1)
                ImGui.SameLine(ImGui.GetContentRegionAvail().X / 2);
            var label = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(key.Replace("show_", "").Replace("msq", "MSQ").Replace("ex_", "EX ").Replace('_', ' '));
            if (ImGui.Checkbox($"{label}##{key}", ref value))
                _ = websiteSettings.UpdateAsync(new { profile = new Dictionary<string, bool> { [key] = value } });
        }
    }
}
