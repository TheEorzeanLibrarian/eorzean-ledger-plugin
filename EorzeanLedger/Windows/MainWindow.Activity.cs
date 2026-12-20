using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using EorzeanLedger.Services;

namespace EorzeanLedger.Windows;

public partial class MainWindow
{
    // Same buckets as the website: 0, 1, 2-3, 4-6, 7+ runs.
    private static int ActivityLevel(int runs) => runs == 0 ? 0 : 1 + new[] { 1, 3, 6 }.Count(cap => runs > cap);

    // A year of UTC days as week columns, like the website's heatmap.
    private static void DrawMentorActivity(MentorActivity activity)
    {
        ImGui.Spacing();
        ImGui.TextColored(Theme.Accent, "Daily activity");
        ImGui.TextUnformatted($"Current streak: {activity.CurrentStreak} days   Longest streak: {activity.LongestStreak} days   {activity.Days.Sum(d => d.Runs)} runs in the last year");

        var runs = activity.Days.ToDictionary(d => d.Date, d => d.Runs);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = today.AddDays(-364);
        start = start.AddDays(-(int)start.DayOfWeek);
        var cell = 9 * ImGuiHelpers.GlobalScale;
        var gap = 2 * ImGuiHelpers.GlobalScale;
        var weeks = (today.DayNumber - start.DayNumber) / 7 + 1;
        var origin = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var accent = Theme.Accent;
        for (var day = start; day <= today; day = day.AddDays(1))
        {
            var index = day.DayNumber - start.DayNumber;
            var min = origin + new Vector2(index / 7 * (cell + gap), index % 7 * (cell + gap));
            var count = runs.GetValueOrDefault(day);
            var alpha = new[] { 0.12f, 0.35f, 0.55f, 0.8f, 1f }[ActivityLevel(count)];
            draw.AddRectFilled(min, min + new Vector2(cell), ImGui.GetColorU32(accent with { W = alpha }), 2 * ImGuiHelpers.GlobalScale);
            if (ImGui.IsMouseHoveringRect(min, min + new Vector2(cell)))
                ImGui.SetTooltip($"{count} runs on {day:yyyy-MM-dd}");
        }
        ImGui.Dummy(new Vector2(weeks * (cell + gap), 7 * (cell + gap)));
    }
}
