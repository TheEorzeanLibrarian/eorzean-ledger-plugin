using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using EorzeanLedger.Services;
using EorzeanLedger.Windows;

namespace EorzeanLedger;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IDutyState DutyState { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IToastGui ToastGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    public const string DiscordInviteUrl = "https://discord.gg/B4pgT3CVsd";
    private const string CommandName = "/eorzeanledger";
    private const string CommandNameShort = "/el";

    public static Configuration Configuration { get; private set; } = null!;
    public static Theme Theme { get; private set; } = null!;

    /// <summary>True only for a local "Dev Plugin Location" build; gates the Settings window's Dev tab.</summary>
    public static bool IsDevInstall => PluginInterface.IsDev;

    public readonly WindowSystem WindowSystem = new("EorzeanLedger");
    private readonly ConfigWindow configWindow;
    private readonly MainWindow mainWindow;

    private readonly ApiClient apiClient;
    private readonly CommendationTracker commendationTracker;
    private readonly DutyTrackingService dutyTrackingService;
    private readonly BaselineImportService baselineImportService;
    private readonly MountSyncService mountSyncService;
    private readonly AchievementSyncService achievementSyncService;
    private readonly MsqSyncService msqSyncService;
    private readonly WebsiteSettingsService websiteSettingsService;
    private readonly FishSyncService fishSyncService;
    private readonly BeastmasterSyncService beastmasterSyncService;
    private readonly BiteTimerService biteTimerService;
    private readonly FishingService fishingService;
    private readonly FishAlertService fishAlertService;

    public Plugin()
    {
        MigrateLegacyConfig();
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        var changed = Configuration.MigrateLegacyToken();
        if (!IsDevInstall && Configuration.ApiBaseUrl != Configuration.ProductionApiBaseUrl)
        {
            Configuration.ApiBaseUrl = Configuration.ProductionApiBaseUrl;
            changed = true;
        }
        if (changed)
            Configuration.Save();

        Theme = new Theme();
        apiClient = new ApiClient();
        commendationTracker = new CommendationTracker();
        dutyTrackingService = new DutyTrackingService(apiClient, commendationTracker);
        baselineImportService = new BaselineImportService();
        mountSyncService = new MountSyncService(apiClient);
        achievementSyncService = new AchievementSyncService(apiClient);
        msqSyncService = new MsqSyncService(apiClient);
        websiteSettingsService = new WebsiteSettingsService(apiClient, msqSyncService);
        fishSyncService = new FishSyncService(apiClient);
        beastmasterSyncService = new BeastmasterSyncService(apiClient);
        biteTimerService = new BiteTimerService(apiClient);
        fishingService = new FishingService(apiClient, fishSyncService);
        fishAlertService = new FishAlertService(fishingService);

        configWindow = new ConfigWindow(this, apiClient, baselineImportService);
        mainWindow = new MainWindow(this, dutyTrackingService, apiClient, mountSyncService, achievementSyncService, msqSyncService, websiteSettingsService, fishSyncService, beastmasterSyncService, biteTimerService, fishingService, fishAlertService);

        WindowSystem.AddWindow(configWindow);
        WindowSystem.AddWindow(mainWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Same as /el.",
            ShowInHelp = false,
        });
        CommandManager.AddHandler(CommandNameShort, new CommandInfo(OnCommand)
        {
            HelpMessage = "Opens the Eorzean Ledger window.\n• /el or /eorzeanledger\n• /el general, mentor, mounts, achievements, msq, fishing, beastmaster or settings",
        });

        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;

        // Retry anything that failed to submit last session.
        _ = apiClient.FlushQueueAsync();
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;

        WindowSystem.RemoveAllWindows();
        configWindow.Dispose();
        mainWindow.Dispose();

        dutyTrackingService.Dispose();
        mountSyncService.Dispose();
        achievementSyncService.Dispose();
        msqSyncService.Dispose();
        fishSyncService.Dispose();
        beastmasterSyncService.Dispose();
        biteTimerService.Dispose();
        fishAlertService.Dispose();
        commendationTracker.Dispose();
        apiClient.Dispose();
        Theme.Dispose();

        CommandManager.RemoveHandler(CommandName);
        CommandManager.RemoveHandler(CommandNameShort);
    }

    private const string CommandUsage = "general | mentor | msq (scenario) | beastmaster (bst) | achievements (ach) | relics | mounts | fishing (fish) | settings";

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "":
                mainWindow.Toggle();
                break;
            case "general":
                mainWindow.OpenTab("General");
                break;
            case "mentor":
                mainWindow.OpenTab("Mentor");
                break;
            case "mounts" or "mount":
                mainWindow.OpenTab("Mounts");
                break;
            case "achievements" or "achievement" or "ach":
                mainWindow.OpenTab("Achievements");
                break;
            case "msq" or "scenario":
                mainWindow.OpenTab("Scenario");
                break;
            case "fishing" or "fish":
                mainWindow.OpenTab("Fishing");
                break;
            case "beastmaster" or "bst":
                mainWindow.OpenTab("Beastmaster");
                break;
            case "relics" or "relic":
                mainWindow.OpenTab("Relics");
                break;
            case "settings" or "config":
                configWindow.IsOpen = true;
                break;
            default:
                ChatGui.PrintError($"Unknown option \"{args.Trim()}\". Use {command} [{CommandUsage}].");
                break;
        }
    }

    // Until 0.2 the plugin was named EorzeanMentorTracker; carry its settings (token, alerts) over once.
    private static void MigrateLegacyConfig()
    {
        var target = PluginInterface.ConfigFile;
        var legacy = new System.IO.FileInfo(System.IO.Path.Combine(target.DirectoryName!, "EorzeanMentorTracker.json"));
        if (target.Exists || !legacy.Exists)
            return;
        var json = System.IO.File.ReadAllText(legacy.FullName).Replace("EorzeanMentorTracker", "EorzeanLedger");
        System.IO.File.WriteAllText(target.FullName, json);
    }

    public void ToggleConfigUi() => configWindow.Toggle();
    public void ToggleMainUi() => mainWindow.Toggle();
}
