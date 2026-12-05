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

    private static void ApplyTheme(bool isDark)
    {
        var res = Application.Current.Resources;

        if (isDark)
        {
            // ============================================
            // LUXURY OBSIDIAN & CYBER MINT PALETTE
            // ============================================
            res["CanvasDarkBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#06080B"));
            res["HeaderDockBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0A0E13"));
            res["SurfaceCardBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0E1318"));
            res["SurfaceCardHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#131B22"));
            res["SurfaceCardSelectedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#101820"));
            res["SurfaceSubCardBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0A0F14"));
            res["HairlineBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#16212B"));
            res["AccentBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A3B35"));

            res["TextHighBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F8FAFC"));
            res["TextMediumBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8"));
            res["TextMutedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748B"));

            // Brand Accents
            res["ElectricCyanBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F2B0"));
            res["AccentBlueBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0DD3BA"));
            res["AccentIndigoBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#06B6D4"));
            res["SuccessGlowBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F2B0"));
            res["DestructiveRedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F43F5E"));
            res["EmeraldGreenBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F2B0"));
            res["AmberWarningBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F59E0B"));
            res["RoseErrorBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F43F5E"));

            // Semantic status ramp (dark) — see App.xaml for the canonical definitions.
            res["DestructiveRedSoftBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F87171"));
            res["DestructiveRedTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FCA5A5"));
            res["DangerSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2A0E0E"));
            res["DangerBorderSoftBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8B2E2E"));
            res["SuccessAccentBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
            res["SuccessTextBrightBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#34D399"));
            res["SuccessSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0D2818"));
            res["SuccessBorderSoftBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3D10B981"));
            res["WarningSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#241B12"));
            res["WarningBorderSoftBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8CF59E0B"));
            res["InfoAccentBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3B82F6"));
            res["PinkAccentBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F472B6"));
            res["IndigoSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E1B4B"));
            res["IndigoAccentBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6366F1"));
            res["IndigoTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A5B4FC"));
            res["AccentHairlineBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2600F2B0"));
            res["GlassBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#26FFFFFF"));

            // Top-nav icon states (dark) — see App.xaml for the canonical definitions.
            res["NavIconMutedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5E6E80"));
            res["NavIconHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9FB0C3"));
            res["NavIconDangerMutedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8C4B58"));
            res["NavIconDangerHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F87171"));
            res["NavActiveGlowColor"] = (Color)ColorConverter.ConvertFromString("#00F2B0");

            // Buttons & Controls
            res["PillButtonBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F161C"));
            res["PillButtonHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#152028"));
            res["PillButtonBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E2E38"));
            res["HeroActionBtnTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#030D0C"));

            // Switches & Progress
            res["TrackBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0E141C"));
            res["TrackThumbBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748B"));
            res["ScrollThumbBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A242E"));
            res["ScrollThumbHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F2B0"));

            // Badges
            res["AdminBadgeBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#081D17"));
            res["AdminBadgeBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F2B0"));
            res["AdminBadgeTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F2B0"));

            res["SafetyBadgeBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#081D17"));
            res["SafetyBadgeBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F2B0"));
            res["SafetyBadgeTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F2B0"));

            res["WarningBadgeBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#261C0D"));
            res["WarningBadgeBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F59E0B"));
            res["WarningBadgeTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F59E0B"));

            // Free-model pill. Unlike the outlined Admin/Safety badges, this one is filled:
            // "this model costs nothing" has to be the first thing the eye lands on in a
            // list of hundreds of paid rows, so the fill carries the signal and the text is
            // the dark shell colour rather than a second green.
            res["FreeBadgeBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F2B0"));
            res["FreeBadgeBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F2B0"));
            res["FreeBadgeTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#04120E"));

            // Modals
            res["ModalSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0B0F14"));
            res["ModalBackdropBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#77030608"));

            // Hero Gradients
            var heroGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            heroGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#00F2B0"), 0.0));
            heroGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0DD3BA"), 0.5));
            heroGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#06B6D4"), 1.0));
            res["BrandHeroGradientBrush"] = heroGrad;

            var heroGradTop = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            heroGradTop.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#00F2B0"), 0.0));
            heroGradTop.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0DD3BA"), 0.5));
            heroGradTop.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#06B6D4"), 1.0));
            res["BrandHeroGradientBrushTop"] = heroGradTop;

            var heroBtn = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            heroBtn.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#00F2B0"), 0.0));
            heroBtn.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0DD3BA"), 0.5));
            heroBtn.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#00BFA5"), 1.0));
            res["HeroActionBtnBrush"] = heroBtn;

            var heroBtnPressed = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            heroBtnPressed.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#00D49B"), 0.0));
            heroBtnPressed.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0BB8A2"), 0.5));
            heroBtnPressed.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#00A38D"), 1.0));
            res["HeroActionBtnPressedBrush"] = heroBtnPressed;

            var outerGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            outerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#121C20"), 0.0));
            outerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#091014"), 1.0));
            res["DoubleBezelOuterBrush"] = outerGrad;

            var innerGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            innerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0D161A"), 0.0));
            innerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#060A0D"), 1.0));
            res["DoubleBezelInnerBrush"] = innerGrad;

            var glassActive = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            glassActive.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#2000F2B0"), 0.0));
            glassActive.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#100DD3BA"), 0.6));
            glassActive.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0800BFA5"), 1.0));
            res["GlassSurfaceActiveBrush"] = glassActive;

            var glassTopBorder = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            glassTopBorder.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#3300F2B0"), 0.0));
            glassTopBorder.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0D0DD3BA"), 0.5));
            glassTopBorder.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#00000000"), 1.0));
            res["GlassTopBorderBrush"] = glassTopBorder;
        }
        else
        {
            // ============================================
            // PRO EYE-COMFORT PORCELAIN & SLATE PALETTE
            // ============================================
            // Calm, glare-free canvas: Slate 100 provides gentle contrast so pure white cards float effortlessly
            res["CanvasDarkBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F1F5F9"));
            res["HeaderDockBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF"));
            res["SurfaceCardBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF"));
            res["SurfaceCardHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F8FAFC"));
            res["SurfaceCardSelectedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F0FDF4"));
            res["SurfaceSubCardBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F8FAFC"));
            res["HairlineBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E2E8F0"));
            res["AccentBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CBD5E1"));

            // Deep, crisp Slate typography for effortless readability without eye strain
            res["TextHighBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F172A"));
            res["TextMediumBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));
            res["TextMutedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748B"));

            // High-contrast Emerald/Teal brand accents in light mode
            res["ElectricCyanBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0D9488"));
            res["AccentBlueBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#059669"));
            res["AccentIndigoBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284C7"));
            res["SuccessGlowBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#059669"));
            res["DestructiveRedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DC2626"));

            // Previously these three were never re-themed, so light mode kept the dark-mode
            // mint/amber/rose values — bright mint on a white canvas is unreadable.
            res["EmeraldGreenBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#047857"));
            res["AmberWarningBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B45309"));
            res["RoseErrorBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#BE123C"));

            // Semantic status ramp (light) — darkened for WCAG AA contrast on white surfaces.
            res["DestructiveRedSoftBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B91C1C"));
            res["DestructiveRedTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9F1239"));
            res["DangerSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEF2F2"));
            res["DangerBorderSoftBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FCA5A5"));
            res["SuccessAccentBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#047857"));
            res["SuccessTextBrightBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#065F46"));
            res["SuccessSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ECFDF5"));
            res["SuccessBorderSoftBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A7F3D0"));
            res["WarningSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFBEB"));
            res["WarningBorderSoftBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDE68A"));
            res["InfoAccentBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284C7"));
            res["PinkAccentBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#BE185D"));
            res["IndigoSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EEF2FF"));
            res["IndigoAccentBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4F46E5"));
            res["IndigoTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3730A3"));
            res["AccentHairlineBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#330D9488"));
            res["GlassBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1F2937"));

            // Top-nav icon states (light) — muted slates stay readable on the porcelain header.
            res["NavIconMutedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748B"));
            res["NavIconHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));
            res["NavIconDangerMutedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#BE123C"));
            res["NavIconDangerHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9F1239"));
            res["NavActiveGlowColor"] = (Color)ColorConverter.ConvertFromString("#0D9488");

            // Buttons & Controls (Clean Slate 50 with crisp borders)
            res["PillButtonBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F8FAFC"));
            res["PillButtonHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F1F5F9"));
            res["PillButtonBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CBD5E1"));
            res["HeroActionBtnTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF"));

            // Switches & Progress
            res["TrackBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E2E8F0"));
            res["TrackThumbBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8"));
            res["ScrollThumbBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CBD5E1"));
            res["ScrollThumbHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0D9488"));

            // Badges (Crisp, high-contrast, WCAG AA compliant)
            res["AdminBadgeBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ECFDF5"));
            res["AdminBadgeBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A7F3D0"));
            res["AdminBadgeTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#047857"));

            res["SafetyBadgeBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ECFDF5"));
            res["SafetyBadgeBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A7F3D0"));
            res["SafetyBadgeTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#047857"));

            res["WarningBadgeBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFBEB"));
            res["WarningBadgeBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDE68A"));
            res["WarningBadgeTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B45309"));

            // Free-model pill. Same filled treatment as the dark theme, with white text on
            // teal-600 (4.6:1) so it still reads as a solid green box on a white card.
            res["FreeBadgeBgBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0D9488"));
            res["FreeBadgeBorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F766E"));
            res["FreeBadgeTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF"));

            // Modals
            res["ModalSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF"));
            res["ModalBackdropBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#600F172A"));

            // Hero Gradients (Refined Teal -> Emerald)
            var heroGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            heroGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0D9488"), 0.0));
            heroGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#059669"), 0.5));
            heroGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#047857"), 1.0));
            res["BrandHeroGradientBrush"] = heroGrad;

            var heroGradTop = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            heroGradTop.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0D9488"), 0.0));
            heroGradTop.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#059669"), 0.5));
            heroGradTop.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#047857"), 1.0));
            res["BrandHeroGradientBrushTop"] = heroGradTop;

            var heroBtn = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            heroBtn.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0D9488"), 0.0));
            heroBtn.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#059669"), 0.5));
            heroBtn.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#047857"), 1.0));
            res["HeroActionBtnBrush"] = heroBtn;

            var heroBtnPressed = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            heroBtnPressed.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0F766E"), 0.0));
            heroBtnPressed.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#047857"), 0.5));
            heroBtnPressed.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#065F46"), 1.0));
            res["HeroActionBtnPressedBrush"] = heroBtnPressed;

            var outerGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            outerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#F1F5F9"), 0.0));
            outerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E2E8F0"), 1.0));
            res["DoubleBezelOuterBrush"] = outerGrad;

            var innerGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            innerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FFFFFF"), 0.0));
            innerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#F8FAFC"), 1.0));
            res["DoubleBezelInnerBrush"] = innerGrad;

            var glassActiveLight = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            glassActiveLight.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1E0D9488"), 0.0));
            glassActiveLight.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0F059669"), 1.0));
            res["GlassSurfaceActiveBrush"] = glassActiveLight;

            var glassTopBorderLight = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            glassTopBorderLight.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#330D9488"), 0.0));
            glassTopBorderLight.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#00000000"), 1.0));
            res["GlassTopBorderBrush"] = glassTopBorderLight;
        }
    }
}
