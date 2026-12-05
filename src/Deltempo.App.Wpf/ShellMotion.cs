using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinTempCleaner;

/// <summary>
/// The WPF motion helper: a small, shared vocabulary
/// for the shipped shell. Only compositor-friendly properties are animated (Opacity and a
/// TranslateTransform), so a transition never triggers a layout pass.
///
/// Everything collapses to its end state when Windows reports that animations are off.
/// Generated storyboards are replaced rather than stacked, so a fast navigation cannot
/// leave two animations fighting over the same element.
/// </summary>
internal static class ShellMotion
{
    private const int EnterMs = 180;
    private const int ExitMs = 120;
    private const int FeedbackMs = 150;
    private const double EnterRisePx = 10;

    private static readonly CubicEase EaseOut = new() { EasingMode = EasingMode.EaseOut };
    private static readonly ConditionalWeakTable<FrameworkElement, Generation> Generations = new();

    private sealed class Generation
    {
        internal Storyboard? Active;
        internal int Token;
    }

    /// <summary>Windows' animation preference, read once at startup at startup.</summary>
    public static bool MotionEnabled { get; } = ReadMotionSetting();

    private static bool ReadMotionSetting()
    {
        try
        {
            // SPI_GETCLIENTAREAANIMATION is what Windows exposes to apps for this preference.
            return SystemParameters.ClientAreaAnimation;
        }
        catch
        {
            return true; // fail open: a settings probe must never disable the shell
        }
    }

    /// <summary>Stops any in-flight animation on the element before a new state is applied.</summary>
    public static void Cancel(FrameworkElement element)
    {
        if (!Generations.TryGetValue(element, out var generation)) return;
        generation.Active?.Stop(element);
        generation.Active = null;
        generation.Token++;
    }

    /// <summary>Fades and lifts an element into place. The caller sets Visibility first.</summary>
    public static void Enter(FrameworkElement element, double risePx = EnterRisePx, int ms = EnterMs)
    {
        if (element is null) return;

        Cancel(element);

        if (!MotionEnabled || !element.IsLoaded)
        {
            element.Opacity = 1;
            element.RenderTransform = null;
            return;
        }

        var transform = new TranslateTransform(0, risePx);
        element.RenderTransform = transform;

        var storyboard = new Storyboard();
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms)) { EasingFunction = EaseOut };
        Storyboard.SetTarget(fade, element);
        Storyboard.SetTargetProperty(fade, new PropertyPath(UIElement.OpacityProperty));

        var rise = new DoubleAnimation(risePx, 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = EaseOut };
        Storyboard.SetTarget(rise, transform);
        Storyboard.SetTargetProperty(rise, new PropertyPath(TranslateTransform.YProperty));

        storyboard.Children.Add(fade);
        storyboard.Children.Add(rise);
        Start(element, storyboard);
    }

    /// <summary>Fades an element out, then collapses it and calls back once.</summary>
    public static void Exit(FrameworkElement element, Action? after = null, int ms = ExitMs)
    {
        if (element is null) return;

        Cancel(element);
        int token;
        if (Generations.TryGetValue(element, out var generation))
        {
            token = generation.Token;
        }
        else
        {
            generation = new Generation();
            Generations.Add(element, generation);
            token = generation.Token;
        }

        if (!MotionEnabled || !element.IsLoaded)
        {
            element.Visibility = Visibility.Collapsed;
            after?.Invoke();
            return;
        }

        var fade = new DoubleAnimation(element.Opacity, 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = EaseOut };
        Storyboard.SetTarget(fade, element);
        Storyboard.SetTargetProperty(fade, new PropertyPath(UIElement.OpacityProperty));

        var storyboard = new Storyboard();
        storyboard.Children.Add(fade);
        storyboard.Completed += (_, _) =>
        {
            if (!Generations.TryGetValue(element, out var current) || current.Token != token) return;
            element.Visibility = Visibility.Collapsed;
            element.Opacity = 1;
            element.RenderTransform = null;
            current.Active = null;
            after?.Invoke();
        };
        Start(element, storyboard);
    }

    /// <summary>Stops storyboards declared in XAML (such as the skeleton shimmer) when the
    /// element is hidden, so an invisible loader never keeps ticking on the UI thread.</summary>
    public static void StopAll(FrameworkElement element)
    {
        if (element is null) return;
        element.BeginAnimation(UIElement.OpacityProperty, null);
        if (Generations.TryGetValue(element, out var generation))
        {
            generation.Active = null;
            generation.Token++;
        }
    }

    /// <summary>Opens an overlay with the same entrance as a workspace surface.</summary>
    public static void OpenOverlay(FrameworkElement overlay)
    {
        if (overlay is null) return;
        overlay.Visibility = Visibility.Visible;
        Enter(overlay, risePx: 12, ms: 200);
    }

    /// <summary>Closes an overlay with a short fade, then collapses it.</summary>
    public static void CloseOverlay(FrameworkElement overlay, Action? after = null)
        => Exit(overlay, after, ms: 140);

    /// <summary>Stops every storyboard in a subtree, including XAML-declared loaders.</summary>
    public static void StopTree(DependencyObject root)
    {
        if (root is null) return;
        if (root is FrameworkElement element)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            if (element.RenderTransform is TranslateTransform translate)
                translate.BeginAnimation(TranslateTransform.YProperty, null);
            Cancel(element);
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            try { StopTree(VisualTreeHelper.GetChild(root, i)); } catch { }
        }
    }

    /// <summary>
    /// Adds quiet hover/press fades to a set of controls. Opacity is the only property
    /// touched, so the existing transform-based button templates keep ownership of lift.
    /// </summary>
    public static void AttachMicroInteractions(params FrameworkElement[] elements)
    {
        if (!MotionEnabled) return;

        foreach (var element in elements)
        {
            if (element is null) continue;
            element.MouseEnter += (_, _) => FadeTo(element, 0.88, 120);
            element.MouseLeave += (_, _) => FadeTo(element, 1, 160);
            element.PreviewMouseDown += (_, _) => FadeTo(element, 0.78, 90);
            element.PreviewMouseUp += (_, _) => FadeTo(element, element.IsMouseOver ? 0.88 : 1, 120);

            if (element is Control control) AttachTransformFeedback(control);
        }
    }

    /// <summary>
    /// Animates the transform pairs the button templates used to snap between. The
    /// template keeps the named transforms; this helper owns the timing and the
    /// reduce-motion decision, so no XAML storyboard can bypass the Windows setting.
    /// </summary>
    private static void AttachTransformFeedback(Control control)
    {
        control.Loaded += (_, _) =>
        {
            control.ApplyTemplate();
            var scale = control.Template?.FindName("ctaScale", control) as ScaleTransform;
            bool isNav = control.Template?.FindName("navTranslate", control) is TranslateTransform;
            var translate =
                control.Template?.FindName("ctaTranslate", control) as TranslateTransform ??
                control.Template?.FindName("pillTranslate", control) as TranslateTransform ??
                (isNav ? control.Template?.FindName("navTranslate", control) as TranslateTransform : null);
            if (translate is null) return;

            double hoverY = isNav ? -0.5 : -1;
            double hoverScale = scale is null ? 1 : 1.015;
            double pressScale = scale is null ? 1 : 0.985;

            control.MouseEnter += (_, _) => AnimateTransforms(scale, translate, hoverScale, hoverY);
            control.MouseLeave += (_, _) => AnimateTransforms(scale, translate, 1, 0);
            control.PreviewMouseDown += (_, _) => AnimateTransforms(scale, translate, pressScale, -hoverY);
            control.PreviewMouseUp += (_, _) => AnimateTransforms(
                scale, translate,
                control.IsMouseOver ? hoverScale : 1,
                control.IsMouseOver ? hoverY : 0);
        };
    }

    private static void AnimateTransforms(ScaleTransform? scale, TranslateTransform translate, double scaleTo, double yTo)
    {
        AnimateDouble(scale, ScaleTransform.ScaleXProperty, scaleTo);
        AnimateDouble(scale, ScaleTransform.ScaleYProperty, scaleTo);
        AnimateDouble(translate, TranslateTransform.YProperty, yTo);
    }

    private static void AnimateDouble(Animatable? target, DependencyProperty property, double to)
    {
        if (target is null) return;
        target.BeginAnimation(property, new DoubleAnimation(to, TimeSpan.FromMilliseconds(FeedbackMs))
        {
            EasingFunction = EaseOut
        });
    }

    private static void FadeTo(FrameworkElement element, double to, int ms)
    {
        if (!element.IsLoaded) return;
        Cancel(element);
        var fade = new DoubleAnimation(element.Opacity, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = EaseOut
        };
        Storyboard.SetTarget(fade, element);
        Storyboard.SetTargetProperty(fade, new PropertyPath(UIElement.OpacityProperty));
        var storyboard = new Storyboard();
        storyboard.Children.Add(fade);
        Start(element, storyboard);
    }

    /// <summary>A short acknowledgement that does not move layout or a neighbour.</summary>
    public static void Pulse(FrameworkElement element)
    {
        if (element is null || !MotionEnabled || !element.IsLoaded) return;

        Cancel(element);
        var fade = new DoubleAnimation(0.65, 1, TimeSpan.FromMilliseconds(FeedbackMs)) { EasingFunction = EaseOut };
        Storyboard.SetTarget(fade, element);
        Storyboard.SetTargetProperty(fade, new PropertyPath(UIElement.OpacityProperty));

        var storyboard = new Storyboard();
        storyboard.Children.Add(fade);
        Start(element, storyboard);
    }

    private static void Start(FrameworkElement element, Storyboard storyboard)
    {
        if (!Generations.TryGetValue(element, out var generation))
        {
            generation = new Generation();
            Generations.Add(element, generation);
        }
        generation.Active = storyboard;
        storyboard.Begin(element, HandoffBehavior.SnapshotAndReplace, true);
    }
}
