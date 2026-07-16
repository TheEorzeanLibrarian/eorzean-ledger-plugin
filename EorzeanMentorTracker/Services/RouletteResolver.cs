using System;
using Dalamud.Game;
using Lumina.Excel.Sheets;

namespace EorzeanMentorTracker.Services;

/// <summary>
/// Resolves whether a duty was entered via Duty Roulette: Mentor, and maps it to the duty
/// name/category strings Eorzean Ledger expects. IDs below were checked against the live
/// ContentRoulette/ContentType/ContentUICategory sheets, not guessed.
/// </summary>
public static class RouletteResolver
{
    /// <summary>ContentRoulette row id for "Duty Roulette: Mentor".</summary>
    public const byte MentorRouletteId = 9;

    private const byte ContentTypeDungeon = 2;
    private const byte ContentTypeGuildhest = 3;
    private const byte ContentTypeTrial = 4;
    private const byte ContentTypeRaid = 5;

    public static bool IsQueuedRouletteMentor(byte rouletteId) => rouletteId == MentorRouletteId;

    /// <summary>
    /// Reads the roulette id the player queued through from the game's ContentsFinder state.
    /// Zero means "not queued via any roulette" (direct/manual queue).
    /// </summary>
    public static unsafe bool TryGetQueuedRouletteId(out byte rouletteId)
    {
        var contentsFinder = FFXIVClientStructs.FFXIV.Client.Game.UI.ContentsFinder.Instance();
        if (contentsFinder == null)
        {
            rouletteId = 0;
            return false;
        }

        rouletteId = contentsFinder->QueueInfo.QueuedContentRouletteId;
        return true;
    }

    /// <summary>
    /// Maps a duty to Eorzean Ledger's fixed category strings. Always resolved against the
    /// English sheet, independent of the client's game language, since the website's duty
    /// catalogue (game_duties table) is seeded in English.
    /// </summary>
    public static string ResolveCategory(ContentFinderCondition duty)
    {
        var uiCategoryName = string.Empty;
        var uiCategorySheet = Plugin.DataManager.GetExcelSheet<ContentUICategory>(ClientLanguage.English);
        if (uiCategorySheet.TryGetRow(duty.ContentUICategory.RowId, out var uiRow))
            uiCategoryName = uiRow.Name.ToString();

        return duty.ContentType.RowId switch
        {
            ContentTypeDungeon => "Dungeon",
            ContentTypeGuildhest => "Guildhest",
            ContentTypeTrial => uiCategoryName.Contains("High-end", StringComparison.OrdinalIgnoreCase)
                ? "Extreme Trial"
                : "Trial",
            ContentTypeRaid => uiCategoryName.Contains("Alliance", StringComparison.OrdinalIgnoreCase)
                ? "Alliance Raid"
                : "Raid",
            _ => "Dungeon",
        };
    }

    /// <summary>Resolves the duty's name in English, matching the website's duty catalogue.</summary>
    public static string ResolveDutyName(ContentFinderCondition duty)
    {
        var englishSheet = Plugin.DataManager.GetExcelSheet<ContentFinderCondition>(ClientLanguage.English);
        if (englishSheet.TryGetRow(duty.RowId, out var englishRow))
        {
            var name = englishRow.Name.ToString();
            if (!string.IsNullOrWhiteSpace(name))
                return name;
        }

        return duty.Name.ToString();
    }

    /// <summary>Resolves a ClassJob row to its abbreviation (e.g. "SAM"), against the English sheet for consistency with <see cref="ResolveDutyName"/>/<see cref="ResolveCategory"/>. Null if it can't be resolved.</summary>
    public static string? ResolveJobAbbreviation(uint classJobId)
    {
        if (classJobId == 0)
            return null;

        var sheet = Plugin.DataManager.GetExcelSheet<ClassJob>(ClientLanguage.English);
        if (!sheet.TryGetRow(classJobId, out var row))
            return null;

        var abbreviation = row.Abbreviation.ToString();
        return string.IsNullOrWhiteSpace(abbreviation) ? null : abbreviation.ToUpperInvariant();
    }
}
