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
        return Create(isLight, config.AccentPreset);
    }

    public static UiTheme Create(bool isLight, AccentPreset preset)
    {
        var (accent, accentHover) = GetAccentColors(preset, isLight);

        if (isLight)
        {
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
                AccentHover: accentHover,
                AccentSoftBg: Color.FromArgb(28, accent),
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
            Accent: accent,
            AccentHover: accentHover,
            AccentSoftBg: Color.FromArgb(36, accent),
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

    public Color GetPowerColor(double watts, bool dimmed = false)
    {
        Color c = watts switch
        {
            >= 80.0 => IsLight ? Color.FromArgb(220, 72, 24) : Color.FromArgb(255, 132, 75),
            >= 40.0 => IsLight ? Color.FromArgb(198, 118, 6) : Color.FromArgb(250, 204, 21),
            >= 12.0 => IsLight ? Color.FromArgb(10, 150, 102) : Color.FromArgb(52, 211, 153),
            > 0.05 => Accent,
            _ => TextMuted
        };
        return dimmed ? Color.FromArgb(145, c) : c;
    }

    private static (Color Accent, Color Hover) GetAccentColors(AccentPreset preset, bool isLight) => preset switch
    {
        AccentPreset.Blue => isLight
            ? (Color.FromArgb(37, 99, 235), Color.FromArgb(29, 78, 216))
            : (Color.FromArgb(96, 165, 250), Color.FromArgb(59, 130, 246)),
        AccentPreset.Emerald => isLight
            ? (Color.FromArgb(5, 150, 105), Color.FromArgb(4, 120, 87))
            : (Color.FromArgb(52, 211, 153), Color.FromArgb(16, 185, 129)),
        AccentPreset.Violet => isLight
            ? (Color.FromArgb(124, 58, 237), Color.FromArgb(109, 40, 217))
            : (Color.FromArgb(167, 139, 250), Color.FromArgb(139, 92, 246)),
        AccentPreset.Amber => isLight
            ? (Color.FromArgb(217, 119, 6), Color.FromArgb(180, 83, 9))
            : (Color.FromArgb(251, 191, 36), Color.FromArgb(245, 158, 11)),
        _ => isLight // Cyan (CUKTECH signature)
            ? (Color.FromArgb(2, 132, 199), Color.FromArgb(3, 105, 161))
            : (Color.FromArgb(56, 189, 248), Color.FromArgb(14, 165, 233))
    };

    public static string ThemeModeLabel(AppThemeMode mode) => mode switch
    {
        AppThemeMode.System => "跟隨系統 (自動)",
        AppThemeMode.Dark => "深色模式 (Dark)",
        AppThemeMode.Light => "淺色模式 (Light)",
        _ => "跟隨系統"
    };

    public static string AccentLabel(AccentPreset preset) => preset switch
    {
        AccentPreset.Cyan => "酷态科青藍 (Cyan)",
        AccentPreset.Blue => "經典蔚藍 (Blue)",
        AccentPreset.Emerald => "翡翠綠 (Emerald)",
        AccentPreset.Violet => "極光紫 (Violet)",
        AccentPreset.Amber => "琥珀橘 (Amber)",
        _ => "酷态科青藍"
    };
}
