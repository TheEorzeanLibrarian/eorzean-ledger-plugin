using Dalamud.Configuration;
using System;

namespace EorzeanLedger;

[Serializable]
public class Configuration : IPluginConfiguration
{
    /// <summary>Default API URL for normal installs. Only the Dev tab can override it.</summary>
    public const string ProductionApiBaseUrl = "https://eorzeanledger.com/api";

    public int Version { get; set; } = 1;

    public string ApiBaseUrl { get; set; } = ProductionApiBaseUrl;

    /// <summary>The plugin access token minted from the website's Settings page.</summary>
    public string? PluginToken { get; set; }

    /// <summary>Display-only, filled in once the token is verified against the API.</summary>
    public string? LinkedCharacterName { get; set; }

    public bool BaselineSet { get; set; }

    public bool EnableTracking { get; set; } = true;

    /// <summary>Push unlocked mounts to the website on login and after each zone change.</summary>
    /// <summary>Plugin look: the website's light or dark book style, or Dalamud's own.</summary>
    public Windows.UiTheme UiTheme { get; set; } = Windows.UiTheme.Light;

    /// <summary>Window background opacity, 0.2 to 1.</summary>
    public float BackgroundOpacity { get; set; } = 1f;

    /// <summary>Fish alerts: fish Item id to real minutes before the window opens.</summary>
    public System.Collections.Generic.Dictionary<int, int> FishAlerts { get; set; } = [];

    public bool AutoSyncMounts { get; set; } = true;

    /// <summary>Ask the server for completed achievements on login (no window needed), then push them.</summary>
    public bool LoadAchievementsOnLogin { get; set; } = true;

    /// <summary>Push completed main scenario quests on login and after each zone change.</summary>
    public bool AutoSyncMsq { get; set; } = true;

    /// <summary>Push the fish and spearfish log on login, after each zone change and after new catches.</summary>
    public bool AutoSyncFish { get; set; } = true;

    /// <summary>Push Master's Bestiary captures on login, after each zone change and after new captures.</summary>
    public bool AutoSyncBeastmaster { get; set; } = true;

    public bool HideCapturedBeasts { get; set; }

    /// <summary>The player's own choice on sharing bite times; null until they make one.</summary>
    public bool? ShareBiteTimes { get; set; }

    /// <summary>Bite times follow fish sync until the player chooses otherwise.</summary>
    public bool SharesBiteTimes() => ShareBiteTimes ?? AutoSyncFish;

    /// <summary>Dev-only: tracks whatever duty starts next, roulette or not, so a quick Guildhest can stand in for a real Mentor pop during testing. Leave off outside development; it submits non-Mentor runs.</summary>
    public bool DevModeTrackAnyDuty { get; set; }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
