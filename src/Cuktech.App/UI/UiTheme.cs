using Cuktech.Core.Config;

namespace Cuktech.App.UI;

public sealed record UiTheme(
    bool IsLight,
    Color WindowBg,
    Color SurfaceBg,
    Color SurfaceAltBg,
    Color SurfaceHoverBg,
    Color InputBg,
    Color Border,
    Color BorderSubtle,
    Color TextPrimary,
    Color TextSecondary,
    Color TextMuted,
    Color Accent,
    Color AccentHover,
    Color AccentSoftBg,
    Color Success,
    Color SuccessSoftBg,
    Color Warning,
    Color WarningSoftBg,
    Color Danger,
    Color DangerSoftBg,
    Color ToggleOffTrack,
    Color ToggleThumb
)
{
    public static bool ResolveIsLight(AppThemeMode mode, bool forTaskbar) => mode switch
    {
        AppThemeMode.Light => true,
        AppThemeMode.Dark => false,
        _ => forTaskbar ? TaskbarHelper.IsLightTaskbar() : TaskbarHelper.IsLightAppsTheme()
    };

    public static UiTheme Create(AppConfig config, bool forTaskbar = false)
    {
        bool isLight = ResolveIsLight(forTaskbar ? config.TaskbarThemeMode : config.ThemeMode, forTaskbar);
        return Create(isLight);
    }

    public static UiTheme Create(bool isLight)
    {
        if (isLight)
        {
            var accent = Color.FromArgb(2, 132, 199); // CUKTECH signature cyan-blue
            return new UiTheme(
                IsLight: true,
                WindowBg: Color.FromArgb(243, 245, 249),
                SurfaceBg: Color.FromArgb(255, 255, 255),
                SurfaceAltBg: Color.FromArgb(246, 248, 252),
                SurfaceHoverBg: Color.FromArgb(234, 239, 247),
                InputBg: Color.FromArgb(255, 255, 255),
                Border: Color.FromArgb(219, 226, 236),
                BorderSubtle: Color.FromArgb(232, 237, 245),
                TextPrimary: Color.FromArgb(15, 23, 42),
                TextSecondary: Color.FromArgb(71, 85, 105),
                TextMuted: Color.FromArgb(116, 130, 150),
                Accent: accent,
                AccentHover: Color.FromArgb(3, 105, 161),
                AccentSoftBg: Color.FromArgb(26, accent),
                Success: Color.FromArgb(16, 158, 102),
                SuccessSoftBg: Color.FromArgb(26, 16, 185, 129),
                Warning: Color.FromArgb(202, 122, 8),
                WarningSoftBg: Color.FromArgb(28, 245, 158, 11),
                Danger: Color.FromArgb(220, 38, 38),
                DangerSoftBg: Color.FromArgb(26, 239, 68, 68),
                ToggleOffTrack: Color.FromArgb(203, 213, 225),
                ToggleThumb: Color.White
            );
        }

        var darkAccent = Color.FromArgb(56, 189, 248);
        return new UiTheme(
            IsLight: false,
            WindowBg: Color.FromArgb(22, 25, 32),
            SurfaceBg: Color.FromArgb(31, 35, 45),
            SurfaceAltBg: Color.FromArgb(26, 30, 39),
            SurfaceHoverBg: Color.FromArgb(42, 48, 62),
            InputBg: Color.FromArgb(20, 23, 30),
            Border: Color.FromArgb(52, 59, 74),
            BorderSubtle: Color.FromArgb(41, 47, 60),
            TextPrimary: Color.FromArgb(241, 245, 249),
            TextSecondary: Color.FromArgb(176, 188, 206),
            TextMuted: Color.FromArgb(124, 138, 160),
            Accent: darkAccent,
            AccentHover: Color.FromArgb(14, 165, 233),
            AccentSoftBg: Color.FromArgb(36, darkAccent),
            Success: Color.FromArgb(52, 211, 153),
            SuccessSoftBg: Color.FromArgb(32, 52, 211, 153),
            Warning: Color.FromArgb(250, 204, 21),
            WarningSoftBg: Color.FromArgb(32, 250, 204, 21),
            Danger: Color.FromArgb(248, 113, 113),
            DangerSoftBg: Color.FromArgb(36, 239, 68, 68),
            ToggleOffTrack: Color.FromArgb(62, 70, 88),
            ToggleThumb: Color.FromArgb(245, 248, 252)
        );
    }

    /// <summary>
    /// High-contrast solid fill colors for white-text buttons in both Dark and Light themes.
    /// </summary>
    public Color AccentButtonBg => IsLight ? Accent : Color.FromArgb(2, 132, 199);
    public Color SuccessButtonBg => IsLight ? Success : Color.FromArgb(16, 158, 102);

    /// <summary>
    /// Power-tier semantic color for immediate visual wattage feedback:
    /// Cyan (&lt;12W), Emerald (12–40W), Amber (40–80W), Coral (&gt;=80W).
    /// </summary>
    public Color GetPowerColor(double watts, bool dimmed = false)
    {
        Color c = watts switch
        {
            >= 80.0 => IsLight ? Color.FromArgb(220, 72, 24) : Color.FromArgb(255, 132, 75),
            >= 40.0 => IsLight ? Color.FromArgb(198, 118, 6) : Color.FromArgb(250, 204, 21),
            >= 12.0 => IsLight ? Color.FromArgb(10, 150, 102) : Color.FromArgb(52, 211, 153),
            _ => Accent
        };
        return dimmed ? Color.FromArgb(145, c) : c;
    }
}
