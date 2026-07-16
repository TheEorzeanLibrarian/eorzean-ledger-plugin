using System.Threading.Tasks;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace EorzeanMentorTracker.Services;

/// <summary>
/// Reads the player's lifetime Mentor Roulette clear count off milestone achievement progress,
/// since FFXIV doesn't expose a direct counter for it. Falls back to null (manual entry in the
/// UI) if progress can't be read. Achievement ids were checked against the live Achievement sheet.
/// </summary>
public sealed class BaselineImportService
{
    private static readonly uint[] MentorMilestoneAchievementIds = [1472, 1473, 1474, 1475, 1603, 1604];

    /// <summary>Queries every milestone achievement and returns the highest value that comes back, since some read 0 or don't respond until an earlier milestone completes.</summary>
    public async Task<int?> TryAutoDetectAsync()
    {
        uint? best = null;

        foreach (var achievementId in MentorMilestoneAchievementIds)
        {
            var current = await RequestProgressAsync(achievementId);
            if (current is { } value && (best == null || value > best))
                best = value;
        }

        return best.HasValue ? (int)best.Value : null;
    }

    private static async Task<uint?> RequestProgressAsync(uint achievementId)
    {
        await Plugin.Framework.RunOnFrameworkThread(() =>
        {
            unsafe
            {
                var achievement = Achievement.Instance();
                achievement->RequestAchievementProgress(achievementId);
            }
        });

        // RequestAchievementProgress is async under the hood, so poll until the server reply lands.
        for (var i = 0; i < 30; i++)
        {
            await Task.Delay(100);

            var value = await Plugin.Framework.RunOnFrameworkThread(() =>
            {
                unsafe
                {
                    var achievement = Achievement.Instance();
                    if (achievement->ProgressAchievementId == achievementId
                        && achievement->ProgressRequestState == Achievement.AchievementState.Loaded)
                        return (uint?)achievement->ProgressCurrent;

                    return (uint?)null;
                }
            });

            if (value != null)
                return value;
        }

        return null;
    }
}
