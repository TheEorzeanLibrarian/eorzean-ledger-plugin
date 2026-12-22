using System;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;
using EorzeanLedger.Services;

namespace EorzeanLedger.Windows;

public class ConfigWindow : Window, IDisposable
{
    private const string DevApiBaseUrl = "http://localhost:6011/api";

    private readonly Plugin plugin;
    private readonly ApiClient apiClient;
    private readonly BaselineImportService baselineImportService;

    private string tokenInput;
    private string verifyStatus = string.Empty;
    private bool verifyInProgress;

    private int baselineInput;
    private string baselineStatus = string.Empty;
    private bool baselineInProgress;

    public ConfigWindow(Plugin plugin, ApiClient apiClient, BaselineImportService baselineImportService)
        : base("Eorzean Ledger - Settings###EorzeanLedgerConfig")
    {
        this.plugin = plugin;
        this.apiClient = apiClient;
        this.baselineImportService = baselineImportService;

        Size = new Vector2(420, 420);
        SizeCondition = ImGuiCond.FirstUseEver;

        tokenInput = Plugin.Configuration.PluginToken ?? string.Empty;
    }

    public void Dispose() { }

    private IDisposable? themeScope;

    public override void PreDraw() => themeScope = Plugin.Theme.Push();

    public override void PostDraw()
    {
        themeScope?.Dispose();
        themeScope = null;
    }

    public override void Draw()
    {
        using var content = Plugin.Theme.PushContent();
        if (!ImGui.BeginTabBar("EorzeanLedgerConfigTabs"))
            return;

        if (ImGui.BeginTabItem("General"))
        {
            DrawGeneralTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Appearance"))
        {
            DrawAppearanceTab();
            ImGui.EndTabItem();
        }

        // Only Dev Plugin Location builds hit this; regular installs never see the tab.
        if (Plugin.IsDevInstall && ImGui.BeginTabItem("Dev"))
        {
            DrawDevTab();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    private static readonly string[] ThemeNames = ["Dalamud (default)", "Eorzean Ledger, light", "Eorzean Ledger, dark"];
    private static readonly UiTheme[] ThemeValues = [UiTheme.Dalamud, UiTheme.Light, UiTheme.Dark];

    private static void DrawAppearanceTab()
    {
        var current = Array.IndexOf(ThemeValues, Plugin.Configuration.UiTheme);
        ImGui.SetNextItemWidth(260);
        if (ImGui.Combo("Theme", ref current, ThemeNames, ThemeNames.Length))
        {
            Plugin.Configuration.UiTheme = ThemeValues[current];
            Plugin.Configuration.Save();
        }
        ImGui.TextWrapped("Light and dark use the website's book style and fonts. Dalamud keeps the standard plugin look.");

        var opacity = Plugin.Configuration.BackgroundOpacity * 100;
        ImGui.SetNextItemWidth(260);
        if (ImGui.SliderFloat("Background opacity", ref opacity, 20, 100, "%.0f%%"))
            Plugin.Configuration.BackgroundOpacity = opacity / 100;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Plugin.Configuration.Save();
    }

    private void DrawGeneralTab()
    {
        ImGui.TextWrapped("Visit https://eorzeanledger.com/, go to Settings > Plugins, and " +
                           "generate (or regenerate) your plugin token there. Paste it below.");
        if (ImGui.Button("Need help? Join our Discord"))
            Util.OpenLink(Plugin.DiscordInviteUrl);
        ImGui.Spacing();

        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputText("Plugin Token", ref tokenInput, 256, ImGuiInputTextFlags.Password))
        {
            Plugin.Configuration.PluginToken = tokenInput;
            Plugin.Configuration.Save();
        }

        if (ImGui.Button("Verify connection") && !verifyInProgress)
        {
            verifyInProgress = true;
            verifyStatus = "Checking...";
            _ = VerifyAsync();
        }

        if (!string.IsNullOrEmpty(verifyStatus))
        {
            ImGui.SameLine();
            ImGui.TextUnformatted(verifyStatus);
        }

        ImGui.Spacing();
        var enableTracking = Plugin.Configuration.EnableTracking;
        if (ImGui.Checkbox("Enable automatic tracking", ref enableTracking))
        {
            Plugin.Configuration.EnableTracking = enableTracking;
            Plugin.Configuration.Save();
        }

        var autoSyncMounts = Plugin.Configuration.AutoSyncMounts;
        if (ImGui.Checkbox("Sync mounts automatically (on login and zone change)", ref autoSyncMounts))
        {
            Plugin.Configuration.AutoSyncMounts = autoSyncMounts;
            Plugin.Configuration.Save();
        }

        var autoSyncBeastmaster = Plugin.Configuration.AutoSyncBeastmaster;
        if (ImGui.Checkbox("Sync Beastmaster captures automatically", ref autoSyncBeastmaster))
        {
            Plugin.Configuration.AutoSyncBeastmaster = autoSyncBeastmaster;
            Plugin.Configuration.Save();
        }

        var loadAchievements = Plugin.Configuration.LoadAchievementsOnLogin;
        if (ImGui.Checkbox("Load achievements on login and sync them", ref loadAchievements))
        {
            Plugin.Configuration.LoadAchievementsOnLogin = loadAchievements;
            Plugin.Configuration.Save();
        }

        var autoSyncMsq = Plugin.Configuration.AutoSyncMsq;
        if (ImGui.Checkbox("Sync Scenario Ledger automatically (on login and zone change)", ref autoSyncMsq))
        {
            Plugin.Configuration.AutoSyncMsq = autoSyncMsq;
            Plugin.Configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("The game only loads achievement data when asked. This asks for it on login, like opening the Achievements window, without opening it.");

        var autoSyncFish = Plugin.Configuration.AutoSyncFish;
        if (ImGui.Checkbox("Sync the fish log automatically (on login, zone change and new catches)", ref autoSyncFish))
        {
            Plugin.Configuration.AutoSyncFish = autoSyncFish;
            Plugin.Configuration.Save();
        }

        var shareBites = Plugin.Configuration.SharesBiteTimes();
        if (ImGui.Checkbox("Share bite times with the Fishing Log", ref shareBites))
        {
            Plugin.Configuration.ShareBiteTimes = shareBites;
            Plugin.Configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Sends the fish, the bait and how long it took to bite for each fish you land. The website shows the combined times on every fish. Follows fish sync until you change it.");

        ImGui.Separator();
        ImGui.TextWrapped("One-time baseline: how many Mentor Roulette runs you'd already cleared " +
                           "before installing this plugin. This is only ever submitted once.");

        if (Plugin.Configuration.BaselineSet)
        {
            ImGui.TextColored(Theme.Good, "Baseline already set for this character.");
        }
        else
        {
            if (ImGui.Button("Try to read from achievements") && !baselineInProgress)
            {
                baselineInProgress = true;
                baselineStatus = "Reading achievement progress (this can take a few seconds)...";
                _ = AutoDetectBaselineAsync();
            }

            ImGui.SetNextItemWidth(120);
            ImGui.InputInt("Clears already done", ref baselineInput);
            if (baselineInput < 0)
                baselineInput = 0;

            if (ImGui.Button("Submit baseline") && !baselineInProgress)
            {
                baselineInProgress = true;
                baselineStatus = "Submitting...";
                _ = SubmitBaselineAsync(baselineInput);
            }

            if (!string.IsNullOrEmpty(baselineStatus))
                ImGui.TextWrapped(baselineStatus);
        }
    }

    private void DrawDevTab()
    {
        ImGui.TextColored(Theme.Bad,
            "NEVER USE THIS IF YOU ARE NOT A DEVELOPER OF THIS PLUGIN!");
        ImGui.TextWrapped("This tab only exists because Dalamud loaded this build from a Dev " +
                           "Plugin Location. It won't appear for anyone who installed the plugin " +
                           "normally.");
        ImGui.Spacing();

        if (ImGui.Button("Use local dev server"))
        {
            Plugin.Configuration.ApiBaseUrl = DevApiBaseUrl;
            Plugin.Configuration.Save();
            tokenInput = Plugin.Configuration.PluginToken ?? string.Empty;
        }
        ImGui.SameLine();
        ImGui.TextUnformatted(DevApiBaseUrl);
        ImGui.TextWrapped("Sets the plugin's API base URL to the local eorzean-ledger " +
                           "docker-compose backend. You'll still need to paste a plugin token " +
                           "minted from that local instance.");

        if (ImGui.Button("Use production server"))
        {
            Plugin.Configuration.ApiBaseUrl = Configuration.ProductionApiBaseUrl;
            Plugin.Configuration.Save();
            tokenInput = Plugin.Configuration.PluginToken ?? string.Empty;
        }

        ImGui.Separator();
        ImGui.TextWrapped("Queueing the real Mentor Roulette repeatedly to test is slow. With this " +
                           "on, the very next duty you start - a Guildhest works great, it's fast - " +
                           "is tracked and submitted as if it came from Mentor Roulette, regardless " +
                           "of how you actually queued it. Leave this off during normal play.");
        var devMode = Plugin.Configuration.DevModeTrackAnyDuty;
        if (ImGui.Checkbox("Dev mode: track the next duty regardless of roulette", ref devMode))
        {
            Plugin.Configuration.DevModeTrackAnyDuty = devMode;
            Plugin.Configuration.Save();
        }
    }

    private async Task VerifyAsync()
    {
        var (success, me, error) = await apiClient.VerifyTokenAsync();
        if (success && me != null)
        {
            Plugin.Configuration.LinkedCharacterName = me.CharacterName;
            Plugin.Configuration.BaselineSet = me.BaselineSet;
            Plugin.Configuration.Save();
            verifyStatus = $"Connected as {me.CharacterName}.";
        }
        else
        {
            verifyStatus = $"Failed: {error}";
        }

        verifyInProgress = false;
    }

    private async Task AutoDetectBaselineAsync()
    {
        var detected = await baselineImportService.TryAutoDetectAsync();
        if (detected.HasValue)
        {
            baselineInput = detected.Value;
            baselineStatus = $"Read {detected.Value} clears from your achievement progress. " +
                              "Adjust if it looks wrong, then Submit.";
        }
        else
        {
            baselineStatus = "Couldn't read it automatically - enter your count manually below.";
        }

        baselineInProgress = false;
    }

    private async Task SubmitBaselineAsync(int clears)
    {
        var (success, error) = await apiClient.SubmitBaselineAsync(clears);
        if (success)
        {
            Plugin.Configuration.BaselineSet = true;
            Plugin.Configuration.Save();
            baselineStatus = "Baseline submitted.";
        }
        else
        {
            baselineStatus = $"Failed: {error}";
        }

        baselineInProgress = false;
    }
}
