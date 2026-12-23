using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cuktech.Core.Config;

public enum TaskbarDisplayMode
{
    DynamicCompact = 0, // Mode C (Default): expand active ports smoothly
    FourPortGrid = 1,   // Mode B: always show 4 ports in 2x2 grid
    PowerBarOnly = 2    // Mode A: compact wattage-only bar
}

public enum TaskbarAnchorSide
{
    TrayLeft = 0,     // Right-anchored immediately left of System Tray (expands leftward)
    TaskbarLeft = 1   // Left-anchored on left edge of Taskbar (expands rightward)
}

public enum TaskbarCrowdedBehavior
{
    AutoEvacuateThenHide = 0, // Auto-compact -> move to free secondary monitor -> hide to tray
    HideToTrayOnly = 1        // Auto-compact -> hide to tray (never switch monitors automatically)
}

public enum AppThemeMode
{
    System = 0,
    Dark = 1,
    Light = 2
}

public enum UiLanguage
{
    TraditionalChinese = 0,
    English = 1
}

/// <summary>
/// Compatible with ~/.cuktech-ultra/config.json from the reference project,
/// extended with Windows taskbar overlay &amp; appearance preferences.
/// </summary>
public sealed class AppConfig
{
    [JsonPropertyName("token")]
    public string Token { get; set; } = "";

    [JsonPropertyName("mac")]
    public string Mac { get; set; } = "";

    [JsonPropertyName("ble_address")]
    public string BleAddress { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "CUKTECH 10 Ultra";

    [JsonPropertyName("did")]
    public string Did { get; set; } = "";

    [JsonPropertyName("model")]
    public string Model { get; set; } = "njcuk.fitting.ad1204";

    [JsonPropertyName("cloud_server")]
    public string CloudServer { get; set; } = "cn";

    [JsonPropertyName("display_mode")]
    public TaskbarDisplayMode DisplayMode { get; set; } = TaskbarDisplayMode.DynamicCompact;

    [JsonPropertyName("anchor_side")]
    public TaskbarAnchorSide AnchorSide { get; set; } = TaskbarAnchorSide.TrayLeft;

    [JsonPropertyName("offset_x")]
    public int OffsetX { get; set; } = 6;

    [JsonPropertyName("target_monitor")]
    public string TargetMonitor { get; set; } = "";

    [JsonPropertyName("hide_in_fullscreen")]
    public bool HideInFullscreen { get; set; } = true;

    [JsonPropertyName("poll_interval_seconds")]
    public int PollIntervalSeconds { get; set; } = 3;

    [JsonPropertyName("show_taskbar_overlay")]
    public bool ShowTaskbarOverlay { get; set; } = true;

    [JsonPropertyName("theme_mode")]
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;

    [JsonPropertyName("taskbar_theme_mode")]
    public AppThemeMode TaskbarThemeMode { get; set; } = AppThemeMode.System;

    [JsonPropertyName("language")]
    public UiLanguage Language { get; set; } = UiLanguage.TraditionalChinese;

    [JsonPropertyName("check_updates_on_startup")]
    public bool CheckUpdatesOnStartup { get; set; } = true;

    [JsonPropertyName("crowded_behavior")]
    public TaskbarCrowdedBehavior CrowdedBehavior { get; set; } = TaskbarCrowdedBehavior.AutoEvacuateThenHide;

    [JsonPropertyName("confirm_high_load_power_off")]
    public bool ConfirmHighLoadPowerOff { get; set; } = true;

    [JsonPropertyName("show_crowded_notification")]
    public bool ShowCrowdedNotification { get; set; } = true;

    [JsonIgnore]
    public bool HasCredentials => !string.IsNullOrWhiteSpace(Token) &&
                                  (!string.IsNullOrWhiteSpace(Mac) || !string.IsNullOrWhiteSpace(BleAddress));
}

public static class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string DefaultConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".cuktech-ultra",
        "config.json");

    public static AppConfig Load(string? path = null)
    {
        var cfgPath = path ?? DefaultConfigPath;
        if (!File.Exists(cfgPath))
            return new AppConfig();

        try
        {
            var json = File.ReadAllText(cfgPath);
            return JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
        }
        catch
        {
            return new AppConfig();
        }
    }

    public static string Save(AppConfig config, string? path = null)
    {
        var cfgPath = path ?? DefaultConfigPath;
        var dir = Path.GetDirectoryName(cfgPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(cfgPath, json);
        return cfgPath;
    }
}
