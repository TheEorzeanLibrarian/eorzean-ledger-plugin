using System;
using Dalamud.Game;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Lumina.Excel.Sheets;

namespace EorzeanMentorTracker.Services;

/// <summary>
/// Counts "You received a player commendation!" chat messages between duty start and close-out.
/// Match text comes from LogMessage row 926 in the client's current language, so this works on
/// EN/DE/FR/JA without hardcoded per-language strings.
/// </summary>
public sealed class CommendationTracker : IDisposable
{
    private const uint CommendationLogMessageId = 926;

    private int count;
    private string? cachedMatchText;
    private ClientLanguage? cachedLanguage;

    public CommendationTracker()
    {
        Plugin.ChatGui.ChatMessage += OnChatMessage;
    }

    public void Dispose()
    {
        Plugin.ChatGui.ChatMessage -= OnChatMessage;
    }

    public void Reset() => count = 0;

    /// <summary>Returns the count accumulated since the last reset, clamped to the backend's 0-7 range.</summary>
    public int ReadAndReset()
    {
        var value = count;
        count = 0;
        return Math.Clamp(value, 0, 7);
    }

    private void OnChatMessage(IHandleableChatMessage message)
    {
        if (message.LogKind != XivChatType.SystemMessage)
            return;

        if (!TryGetMatchText(out var matchText))
            return;

        if (message.Message.TextValue.Contains(matchText, StringComparison.Ordinal))
            count++;
    }

    private bool TryGetMatchText(out string matchText)
    {
        var language = Plugin.DataManager.Language;
        if (cachedMatchText == null || cachedLanguage != language)
        {
            var sheet = Plugin.DataManager.GetExcelSheet<LogMessage>();
            if (sheet.TryGetRow(CommendationLogMessageId, out var row))
            {
                cachedMatchText = row.Text.ToString();
                cachedLanguage = language;
            }
        }

        matchText = cachedMatchText ?? string.Empty;
        return !string.IsNullOrEmpty(matchText);
    }
}
