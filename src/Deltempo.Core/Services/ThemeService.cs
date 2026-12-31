using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace WinTempCleaner.Services;

public static class ThemeService
{
    private static AppThemeMode _mode = AppThemeMode.Dark;

    public static AppThemeMode Mode => _mode;

    /// <summary>True for Dark, false for Light, or the Windows app mode for System.</summary>
    public static bool IsDarkMode => IsDarkForMode(_mode);

    public static bool SystemUsesDarkMode
    {
        get
        {
            try
            {
                object? value = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", null);
                return value is int light ? light == 0 : true;
            }
            catch
            {
                return true;
            }
        }
    }

    public static bool IsDarkForMode(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Dark => true,
        AppThemeMode.Light => false,
        _ => SystemUsesDarkMode
    };

    public static void SetMode(AppThemeMode mode)
    {
        _mode = mode;
        ApplyTheme(IsDarkMode);
    }

    /// <summary>Legacy entry point: the header toggle picks an explicit Dark/Light mode.</summary>
    public static void SetTheme(bool isDark)
    {
        _mode = isDark ? AppThemeMode.Dark : AppThemeMode.Light;
        ApplyTheme(isDark);
    }

    /// <summary>Re-applies the palette when Windows switches app mode under System mode.</summary>
    public static void RefreshSystemTheme()
    {
        if (_mode == AppThemeMode.System) ApplyTheme(IsDarkMode);
    }

    private static SolidColorBrush Solid(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static void ApplyTheme(bool isDark)
    {
        var res = Application.Current.Resources;

        // Neutral graphite (dark) / paper (light), one signal accent, semantic status colours.
        // Keep every key in sync with the initial palette in App.xaml.
        if (isDark)
        {
            res["CanvasDarkBrush"] = Solid("#0F1115");
            res["HeaderDockBrush"] = Solid("#15181D");
            res["SurfaceCardBrush"] = Solid("#181C22");
            res["SurfaceCardHoverBrush"] = Solid("#20252D");
            res["SurfaceCardSelectedBrush"] = Solid("#1C2A2A");
            res["SurfaceSubCardBrush"] = Solid("#12151A");
            res["HairlineBorderBrush"] = Solid("#2B313A");
            res["NavDividerBrush"] = Solid("#3B434E");
            res["AccentBorderBrush"] = Solid("#2A5E57");

            res["TextHighBrush"] = Solid("#F3F5F7");
            res["TextMediumBrush"] = Solid("#B6C0CB");
            res["TextMutedBrush"] = Solid("#929EAC");

            res["PillButtonBgBrush"] = Solid("#1B2027");
            res["PillButtonHoverBrush"] = Solid("#242B34");
            res["PillButtonBorderBrush"] = Solid("#343C47");
            res["HeroActionBtnTextBrush"] = Solid("#07110F");

            res["TrackBgBrush"] = Solid("#1A2027");
            res["TrackThumbBrush"] = Solid("#8B98A8");
            res["ScrollThumbBrush"] = Solid("#647486");
            res["ScrollThumbHoverBrush"] = Solid("#2DD4BF");

            res["AdminBadgeBgBrush"] = Solid("#12231F");
            res["AdminBadgeBorderBrush"] = Solid("#2E6B60");
            res["AdminBadgeTextBrush"] = Solid("#7DDECF");
            res["SafetyBadgeBgBrush"] = Solid("#12231F");
            res["SafetyBadgeBorderBrush"] = Solid("#2E6B60");
            res["SafetyBadgeTextBrush"] = Solid("#7DDECF");
            res["WarningBadgeBgBrush"] = Solid("#2A2115");
            res["WarningBadgeBorderBrush"] = Solid("#6B5226");
            res["WarningBadgeTextBrush"] = Solid("#E0A43A");
            res["FreeBadgeBgBrush"] = Solid("#2DD4BF");
            res["FreeBadgeBorderBrush"] = Solid("#2DD4BF");
            res["FreeBadgeTextBrush"] = Solid("#07110F");

            res["ModalSurfaceBrush"] = Solid("#14171C");
            res["ModalBackdropBrush"] = Solid("#99090B0E");

            res["ElectricCyanBrush"] = Solid("#2DD4BF");
            res["AccentBlueBrush"] = Solid("#2DD4BF");
            res["AccentIndigoBrush"] = Solid("#2DD4BF");
            res["AccentVioletBrush"] = Solid("#2DD4BF");
            res["EmeraldGreenBrush"] = Solid("#2DD4BF");
            res["SuccessGlowBrush"] = Solid("#2DD4BF");

            res["AmberWarningBrush"] = Solid("#E0A43A");
            res["RoseErrorBrush"] = Solid("#F87171");
            res["DestructiveRedBrush"] = Solid("#F87171");

            res["DestructiveRedSoftBrush"] = Solid("#F87171");
            res["DestructiveRedTextBrush"] = Solid("#FCA5A5");
            res["DangerSurfaceBrush"] = Solid("#2A1719");
            res["DangerBorderSoftBrush"] = Solid("#7F3034");
            res["SuccessAccentBrush"] = Solid("#2DD4BF");
            res["SuccessTextBrightBrush"] = Solid("#5EEAD4");
            res["SuccessSurfaceBrush"] = Solid("#12231F");
            res["SuccessBorderSoftBrush"] = Solid("#2C6B5F");
            res["WarningSurfaceBrush"] = Solid("#2A2115");
            res["WarningBorderSoftBrush"] = Solid("#6B5226");
            res["InfoAccentBrush"] = Solid("#2DD4BF");
            res["PinkAccentBrush"] = Solid("#2DD4BF");
            res["IndigoSurfaceBrush"] = Solid("#1B2228");
            res["IndigoAccentBrush"] = Solid("#2DD4BF");
            res["IndigoTextBrush"] = Solid("#C9D2DC");
            res["AccentHairlineBrush"] = Solid("#4D2DD4BF");
            res["GlassBorderBrush"] = Solid("#2B313A");

            res["BrandHeroGradientBrush"] = Solid("#2DD4BF");
            res["BrandHeroGradientBrushTop"] = Solid("#2DD4BF");
            res["DoubleBezelOuterBrush"] = Solid("#12151A");
            res["DoubleBezelInnerBrush"] = Solid("#181C22");
            res["HeroActionBtnBrush"] = Solid("#2DD4BF");
            res["HeroActionBtnPressedBrush"] = Solid("#25BFB0");
            res["GlassHighlightBrush"] = Solid("#00000000");
            res["GlassTopBorderBrush"] = Solid("#2B313A");
            res["GlassSurfaceActiveBrush"] = Solid("#1C2A2A");

            res["NavIconMutedBrush"] = Solid("#7C8A9A");
            res["NavIconHoverBrush"] = Solid("#C9D2DC");
            res["NavIconDangerMutedBrush"] = Solid("#B56570");
            res["NavIconDangerHoverBrush"] = Solid("#F87171");
            res["NavActiveGlowColor"] = (Color)ColorConverter.ConvertFromString("#2DD4BF");
        }
        else
        {
            res["CanvasDarkBrush"] = Solid("#F4F5F7");
            res["HeaderDockBrush"] = Solid("#FFFFFF");
            res["SurfaceCardBrush"] = Solid("#FFFFFF");
            res["SurfaceCardHoverBrush"] = Solid("#F6F7F9");
            res["SurfaceCardSelectedBrush"] = Solid("#EAF4F2");
            res["SurfaceSubCardBrush"] = Solid("#F8F9FA");
            res["HairlineBorderBrush"] = Solid("#D8DDE3");
            res["NavDividerBrush"] = Solid("#C3CAD3");
            res["AccentBorderBrush"] = Solid("#A8CEC8");

            res["TextHighBrush"] = Solid("#12171E");
            res["TextMediumBrush"] = Solid("#38434F");
            res["TextMutedBrush"] = Solid("#5B6672");

            res["PillButtonBgBrush"] = Solid("#FFFFFF");
            res["PillButtonHoverBrush"] = Solid("#F1F3F5");
            res["PillButtonBorderBrush"] = Solid("#CBD2DA");
            res["HeroActionBtnTextBrush"] = Solid("#FFFFFF");

            res["TrackBgBrush"] = Solid("#E4E8ED");
            res["TrackThumbBrush"] = Solid("#7C8896");
            res["ScrollThumbBrush"] = Solid("#778391");
            res["ScrollThumbHoverBrush"] = Solid("#0F766E");

            res["AdminBadgeBgBrush"] = Solid("#EAF4F2");
            res["AdminBadgeBorderBrush"] = Solid("#A8CEC8");
            res["AdminBadgeTextBrush"] = Solid("#0F5F57");
            res["SafetyBadgeBgBrush"] = Solid("#EAF4F2");
            res["SafetyBadgeBorderBrush"] = Solid("#A8CEC8");
            res["SafetyBadgeTextBrush"] = Solid("#0F5F57");
            res["WarningBadgeBgBrush"] = Solid("#FFF8E8");
            res["WarningBadgeBorderBrush"] = Solid("#E4C67A");
            res["WarningBadgeTextBrush"] = Solid("#9A570E");
            res["FreeBadgeBgBrush"] = Solid("#0F766E");
            res["FreeBadgeBorderBrush"] = Solid("#0F766E");
            res["FreeBadgeTextBrush"] = Solid("#FFFFFF");

            res["ModalSurfaceBrush"] = Solid("#FFFFFF");
            res["ModalBackdropBrush"] = Solid("#660E1116");

            res["ElectricCyanBrush"] = Solid("#0F766E");
            res["AccentBlueBrush"] = Solid("#0F766E");
            res["AccentIndigoBrush"] = Solid("#0F766E");
            res["AccentVioletBrush"] = Solid("#0F766E");
            res["EmeraldGreenBrush"] = Solid("#0F766E");
            res["SuccessGlowBrush"] = Solid("#0F766E");

            res["AmberWarningBrush"] = Solid("#9A570E");
            res["RoseErrorBrush"] = Solid("#C62828");
            res["DestructiveRedBrush"] = Solid("#C62828");

            res["DestructiveRedSoftBrush"] = Solid("#C62828");
            res["DestructiveRedTextBrush"] = Solid("#991B1B");
            res["DangerSurfaceBrush"] = Solid("#FDF0F0");
            res["DangerBorderSoftBrush"] = Solid("#E8A6A6");
            res["SuccessAccentBrush"] = Solid("#0F766E");
            res["SuccessTextBrightBrush"] = Solid("#0B5C56");
            res["SuccessSurfaceBrush"] = Solid("#EAF4F2");
            res["SuccessBorderSoftBrush"] = Solid("#9ACFC7");
            res["WarningSurfaceBrush"] = Solid("#FFF8E8");
            res["WarningBorderSoftBrush"] = Solid("#E4C67A");
            res["InfoAccentBrush"] = Solid("#0F766E");
            res["PinkAccentBrush"] = Solid("#0F766E");
            res["IndigoSurfaceBrush"] = Solid("#EEF2F4");
            res["IndigoAccentBrush"] = Solid("#0F766E");
            res["IndigoTextBrush"] = Solid("#33424E");
            res["AccentHairlineBrush"] = Solid("#330F766E");
            res["GlassBorderBrush"] = Solid("#D8DDE3");

            res["BrandHeroGradientBrush"] = Solid("#0F766E");
            res["BrandHeroGradientBrushTop"] = Solid("#0F766E");
            res["DoubleBezelOuterBrush"] = Solid("#F4F5F7");
            res["DoubleBezelInnerBrush"] = Solid("#FFFFFF");
            res["HeroActionBtnBrush"] = Solid("#0F766E");
            res["HeroActionBtnPressedBrush"] = Solid("#0B5C56");
            res["GlassHighlightBrush"] = Solid("#00000000");
            res["GlassTopBorderBrush"] = Solid("#D8DDE3");
            res["GlassSurfaceActiveBrush"] = Solid("#EAF4F2");

            res["NavIconMutedBrush"] = Solid("#5B6672");
            res["NavIconHoverBrush"] = Solid("#1F2A35");
            res["NavIconDangerMutedBrush"] = Solid("#A33A45");
            res["NavIconDangerHoverBrush"] = Solid("#B91C1C");
            res["NavActiveGlowColor"] = (Color)ColorConverter.ConvertFromString("#0F766E");
        }
    }
}
