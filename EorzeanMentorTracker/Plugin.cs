using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;

namespace EorzeanMentorTracker;

/// <summary>Final release: the plugin continues as Eorzean Ledger (InternalName EorzeanLedger) in the same repository.</summary>
public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("EorzeanMentorTracker");
    private readonly MovedWindow window = new();

    public Plugin()
    {
        windowSystem.AddWindow(window);
        PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += Open;
        PluginInterface.UiBuilder.OpenConfigUi += Open;
    }

    private void Open() => window.IsOpen = true;

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= Open;
        PluginInterface.UiBuilder.OpenConfigUi -= Open;
        windowSystem.RemoveAllWindows();
    }

    private sealed class MovedWindow : Window
    {
        public MovedWindow() : base("Eorzean Mentor Tracker is now Eorzean Ledger###EorzeanMentorTrackerMoved")
        {
            IsOpen = true;
            Size = new Vector2(460, 0);
            SizeCondition = ImGuiCond.Appearing;
            Flags = ImGuiWindowFlags.AlwaysAutoResize;
        }

        public override void Draw()
        {
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 28);
            ImGui.TextUnformatted("This plugin has a new name: Eorzean Ledger. This version no longer syncs anything.");
            ImGui.Spacing();
            ImGui.TextUnformatted("1. Open the plugin installer and install \"Eorzean Ledger\". It comes from the same repository, so there is nothing to add.");
            ImGui.TextUnformatted("2. Your settings, including your plugin token, carry over to it automatically.");
            ImGui.TextUnformatted("3. Uninstall this plugin, \"Eorzean Mentor Tracker (retired)\".");
            ImGui.PopTextWrapPos();
            ImGui.Spacing();
            if (ImGui.Button("Find Eorzean Ledger in the plugin installer"))
                PluginInterface.OpenPluginInstallerTo(PluginInstallerOpenKind.AllPlugins, "Eorzean Ledger");
        }
    }
}
