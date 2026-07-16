using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using EorzeanMentorTracker.Services;

namespace EorzeanMentorTracker.Windows;

public class MainWindow : Window, IDisposable
{
    private readonly Plugin plugin;
    private readonly DutyTrackingService dutyTrackingService;
    private readonly ApiClient apiClient;

    public MainWindow(Plugin plugin, DutyTrackingService dutyTrackingService, ApiClient apiClient)
        : base("Eorzean Ledger - Mentor Tracker###EorzeanMentorTrackerMain")
    {
        this.plugin = plugin;
        this.dutyTrackingService = dutyTrackingService;
        this.apiClient = apiClient;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(300, 150),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public void Dispose() { }

    public override void Draw()
    {
        var linked = Plugin.Configuration.LinkedCharacterName;
        ImGui.TextUnformatted(string.IsNullOrEmpty(linked)
            ? "Not connected to Eorzean Ledger yet."
            : $"Linked character: {linked}");

        ImGui.Spacing();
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
            ImGui.TextColored(new Vector4(0.9f, 0.7f, 0.2f, 1f), $"{pending} run(s) waiting to be resubmitted.");

        ImGui.Spacing();
        if (ImGui.Button("Open Settings"))
            plugin.ToggleConfigUi();
    }
}
