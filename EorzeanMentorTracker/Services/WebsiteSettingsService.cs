using System;
using System.Threading.Tasks;

namespace EorzeanMentorTracker.Services;

/// <summary>The account's website settings (spoiler hiding, public profile visibility), readable and editable in game.</summary>
public sealed class WebsiteSettingsService(ApiClient apiClient, MsqSyncService msqSync)
{
    public PluginSettings? Settings { get; private set; }
    public string? Error { get; private set; }
    public bool NotAvailable { get; private set; }
    public bool IsBusy { get; private set; }

    /// <summary>True when the account hides spoilers and this content's patch is past the character's MSQ.</summary>
    public bool IsSpoiler(string? patch) =>
        Settings?.HideSpoilers == true
        && msqSync.FurthestPatch is { } reached
        && MsqSyncService.ParsePatch(patch) is { } contentPatch
        && contentPatch > reached;

    public Task LoadAsync() => Apply(apiClient.GetSettingsAsync);

    public Task UpdateAsync(object partial) => Apply(() => apiClient.UpdateSettingsAsync(partial));

    private async Task Apply(Func<Task<ApiResult<PluginSettings>>> call)
    {
        if (IsBusy)
            return;
        IsBusy = true;
        try
        {
            var result = await call();
            NotAvailable = result.NotAvailable;
            Error = result.Error;
            if (result.Ok)
                Settings = result.Value;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
