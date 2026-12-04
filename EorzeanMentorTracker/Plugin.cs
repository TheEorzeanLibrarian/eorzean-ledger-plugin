using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using EorzeanMentorTracker.Services;
using EorzeanMentorTracker.Windows;

namespace EorzeanMentorTracker;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IDutyState DutyState { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/eorzeanmentor";
    private const string CommandNameShort = "/em";
    private const string NewRepoUrl = "https://raw.githubusercontent.com/TheEorzeanLibrarian/eorzean-mentor-plugin/main/repo.json";

    public static Configuration Configuration { get; private set; } = null!;

    /// <summary>True only for a local "Dev Plugin Location" build; gates the Settings window's Dev tab.</summary>
    public static bool IsDevInstall => PluginInterface.IsDev;

    public readonly WindowSystem WindowSystem = new("EorzeanMentorTracker");
    private readonly ConfigWindow configWindow;
    private readonly MainWindow mainWindow;

    private readonly ApiClient apiClient;
    private readonly CommendationTracker commendationTracker;
    private readonly DutyTrackingService dutyTrackingService;
    private readonly BaselineImportService baselineImportService;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        if (!IsDevInstall && Configuration.ApiBaseUrl != Configuration.ProductionApiBaseUrl)
        {
            Configuration.ApiBaseUrl = Configuration.ProductionApiBaseUrl;
            Configuration.Save();
        }

        apiClient = new ApiClient();
        commendationTracker = new CommendationTracker();
        dutyTrackingService = new DutyTrackingService(apiClient, commendationTracker);
        baselineImportService = new BaselineImportService();

        configWindow = new ConfigWindow(this, apiClient, baselineImportService);
        mainWindow = new MainWindow(this, dutyTrackingService, apiClient);

        WindowSystem.AddWindow(configWindow);
        WindowSystem.AddWindow(mainWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Opens the Eorzean Ledger - Mentor Tracker status window.",
        });
        CommandManager.AddHandler(CommandNameShort, new CommandInfo(OnCommand)
        {
            HelpMessage = "Opens the Eorzean Ledger - Mentor Tracker status window. (short for /eorzeanmentor)",
        });

        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;

        if (PluginInterface.SourceRepository.Contains("codeberg.org", System.StringComparison.OrdinalIgnoreCase))
        {
            ClientState.Login += ShowRepoMovedNotice;
            if (ClientState.IsLoggedIn)
                ShowRepoMovedNotice();
        }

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
        commendationTracker.Dispose();
        apiClient.Dispose();

        CommandManager.RemoveHandler(CommandName);
        CommandManager.RemoveHandler(CommandNameShort);
        ClientState.Login -= ShowRepoMovedNotice;
    }

    // Codeberg repo is retired; installs from it stop getting updates once it is deleted.
    private static void ShowRepoMovedNotice() =>
        ChatGui.PrintError(
            "[Mentor Tracker] This plugin moved to GitHub. In /xlsettings > Experimental, replace the Codeberg " +
            $"custom repository with {NewRepoUrl}, then reinstall the plugin to keep getting updates.");

    private void OnCommand(string command, string args) => mainWindow.Toggle();

    public void ToggleConfigUi() => configWindow.Toggle();
    public void ToggleMainUi() => mainWindow.Toggle();
}
