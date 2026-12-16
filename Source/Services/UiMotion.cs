using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace InterestCalculatorNative;

public static class UiMotion
{
    private static readonly Windows.UI.ViewManagement.UISettings SystemUi = new();
    public static bool AnimationsAllowed => SystemUi.AnimationsEnabled;
    /// <summary>
    /// Computes concentric inner corner radius:
    /// - Shares circle center: outerRadius - outerBorderWidth - padding
    /// - Clamps to at least outerRadius / 2
    /// - Eases back to naturalRadius once padding >= 2 * outerRadius
    /// </summary>
    public static CornerRadius ConcentricRadius(double outerRadius, double outerBorderWidth, double padding, double naturalRadius = 6)
    {
        if (padding >= outerRadius * 2)
            return new CornerRadius(naturalRadius);

        var inner = Math.Max(outerRadius / 2.0, outerRadius - outerBorderWidth - padding);
        return new CornerRadius(inner);
    }

    /// <summary>
    /// Tactile "Pulse to Confirm" on primary save buttons:
    /// transitions color, morphs icon to checkmark, and pulses scale.
    /// </summary>
    public static async Task PulseConfirmAsync(Button button, string confirmLabel = "Saved")
    {
        var originalContent = button.Content;
        var originalBg = button.Background;

        button.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        if (button.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform { ScaleX = 1, ScaleY = 1 };
            button.RenderTransform = scale;
        }

        var checkStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var checkIcon = new FontIcon { Glyph = "\uE73E", FontSize = 14 };
        var label = new TextBlock { Text = confirmLabel, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        checkStack.Children.Add(checkIcon);
        checkStack.Children.Add(label);

        button.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 17, 97, 73));
        await MorphContentAsync(button, checkStack);

        if (AnimationsAllowed)
        {
            var sb = new Storyboard();
            var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 };

            var animX = new DoubleAnimationUsingKeyFrames();
            animX.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(0), Value = 0.96 });
            animX.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(140), Value = 1.04, EasingFunction = ease });
            animX.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(280), Value = 1.0 });
            Storyboard.SetTarget(animX, scale);
            Storyboard.SetTargetProperty(animX, "ScaleX");

            var animY = new DoubleAnimationUsingKeyFrames();
            animY.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(0), Value = 0.96 });
            animY.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(140), Value = 1.04, EasingFunction = ease });
            animY.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(280), Value = 1.0 });
            Storyboard.SetTarget(animY, scale);
            Storyboard.SetTargetProperty(animY, "ScaleY");

            sb.Children.Add(animX);
            sb.Children.Add(animY);
            sb.Begin();
        }

        await Task.Delay(1400);
        if (button.IsLoaded)
        {
            button.Background = originalBg;
            await MorphContentAsync(button, originalContent);
        }
    }

    /// <summary>
    /// Crossfade & scale transition when swapping icon/content states.
    /// </summary>
    public static async Task MorphContentAsync(ContentControl target, object newContent)
    {
        if (!AnimationsAllowed)
        {
            target.Content = newContent;
            return;
        }

        target.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        if (target.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform { ScaleX = 1, ScaleY = 1 };
            target.RenderTransform = scale;
        }

        var outSb = new Storyboard();
        var fadeOut = new DoubleAnimation { To = 0.25, Duration = TimeSpan.FromMilliseconds(75) };
        var shrinkX = new DoubleAnimation { To = 0.92, Duration = TimeSpan.FromMilliseconds(75) };
        var shrinkY = new DoubleAnimation { To = 0.92, Duration = TimeSpan.FromMilliseconds(75) };
        Storyboard.SetTarget(fadeOut, target); Storyboard.SetTargetProperty(fadeOut, "Opacity");
        Storyboard.SetTarget(shrinkX, scale); Storyboard.SetTargetProperty(shrinkX, "ScaleX");
        Storyboard.SetTarget(shrinkY, scale); Storyboard.SetTargetProperty(shrinkY, "ScaleY");
        outSb.Children.Add(fadeOut); outSb.Children.Add(shrinkX); outSb.Children.Add(shrinkY);
        outSb.Begin();

        await Task.Delay(75);
        target.Content = newContent;

        var inSb = new Storyboard();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fadeIn = new DoubleAnimation { To = 1.0, Duration = TimeSpan.FromMilliseconds(130), EasingFunction = ease };
        var growX = new DoubleAnimation { To = 1.0, Duration = TimeSpan.FromMilliseconds(130), EasingFunction = ease };
        var growY = new DoubleAnimation { To = 1.0, Duration = TimeSpan.FromMilliseconds(130), EasingFunction = ease };
        Storyboard.SetTarget(fadeIn, target); Storyboard.SetTargetProperty(fadeIn, "Opacity");
        Storyboard.SetTarget(growX, scale); Storyboard.SetTargetProperty(growX, "ScaleX");
        Storyboard.SetTarget(growY, scale); Storyboard.SetTargetProperty(growY, "ScaleY");
        inSb.Children.Add(fadeIn); inSb.Children.Add(growX); inSb.Children.Add(growY);
        inSb.Begin();
    }

    /// <summary>
    /// Smoothly expands a shared panel in place instead of an abrupt visibility snap.
    /// </summary>
    public static void ExpandElement(FrameworkElement element, bool expand)
    {
        if (!expand)
        {
            element.Visibility = Visibility.Collapsed;
            return;
        }

        element.Visibility = Visibility.Visible;
        if (!AnimationsAllowed) return;

        element.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.0);
        if (element.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform { ScaleX = 1, ScaleY = 0.94 };
            element.RenderTransform = scale;
        }
        else
        {
            scale.ScaleY = 0.94;
        }
        element.Opacity = 0.0;

        var sb = new Storyboard();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var growY = new DoubleAnimation { To = 1.0, Duration = TimeSpan.FromMilliseconds(180), EasingFunction = ease };
        var fadeIn = new DoubleAnimation { To = 1.0, Duration = TimeSpan.FromMilliseconds(180), EasingFunction = ease };
        Storyboard.SetTarget(growY, scale); Storyboard.SetTargetProperty(growY, "ScaleY");
        Storyboard.SetTarget(fadeIn, element); Storyboard.SetTargetProperty(fadeIn, "Opacity");
        sb.Children.Add(growY); sb.Children.Add(fadeIn);
        sb.Begin();
    }

    /// <summary>
    /// Reveal an incoming status banner/card using a clip-mask wipe rather than plain fade.
    /// </summary>
    public static void RevealWithMask(FrameworkElement element)
    {
        if (!AnimationsAllowed) return;
        element.UpdateLayout();
        var width = element.ActualWidth > 0 ? element.ActualWidth : 600;
        var height = element.ActualHeight > 0 ? element.ActualHeight : 120;

        var clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, 0, height) };
        element.Clip = clip;

        var sb = new Storyboard();
        var anim = new ObjectAnimationUsingKeyFrames();
        const int steps = 10;
        for (var i = 1; i <= steps; i++)
        {
            var t = (double)i / steps;
            var eased = 1 - Math.Pow(1 - t, 3);
            anim.KeyFrames.Add(new DiscreteObjectKeyFrame
            {
                KeyTime = TimeSpan.FromMilliseconds(i * 18),
                Value = new Windows.Foundation.Rect(0, 0, width * eased, height + 20)
            });
        }
        Storyboard.SetTarget(anim, clip);
        Storyboard.SetTargetProperty(anim, "Rect");
        sb.Children.Add(anim);
        sb.Completed += (_, _) => element.Clip = null;
        sb.Begin();
    }

    /// <summary>
    /// Stage the focus: gently dim and step back background content while a modal/dialog is active.
    /// </summary>
    public static void SetBackgroundStageDimmed(FrameworkElement backgroundRoot, bool dimmed)
    {
        if (!AnimationsAllowed)
        {
            backgroundRoot.Opacity = dimmed ? 0.65 : 1.0;
            return;
        }
        backgroundRoot.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        if (backgroundRoot.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform { ScaleX = 1, ScaleY = 1 };
            backgroundRoot.RenderTransform = scale;
        }

        var sb = new Storyboard();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var targetScale = dimmed ? 0.985 : 1.0;
        var targetOpacity = dimmed ? 0.65 : 1.0;

        var ax = new DoubleAnimation { To = targetScale, Duration = TimeSpan.FromMilliseconds(180), EasingFunction = ease };
        var ay = new DoubleAnimation { To = targetScale, Duration = TimeSpan.FromMilliseconds(180), EasingFunction = ease };
        var ao = new DoubleAnimation { To = targetOpacity, Duration = TimeSpan.FromMilliseconds(180), EasingFunction = ease };

        Storyboard.SetTarget(ax, scale); Storyboard.SetTargetProperty(ax, "ScaleX");
        Storyboard.SetTarget(ay, scale); Storyboard.SetTargetProperty(ay, "ScaleY");
        Storyboard.SetTarget(ao, backgroundRoot); Storyboard.SetTargetProperty(ao, "Opacity");

        sb.Children.Add(ax); sb.Children.Add(ay); sb.Children.Add(ao);
        sb.Begin();
    }

    private static readonly ConditionalWeakTable<InfoBar, DispatcherQueueTimer> InfoBarTimers = new();

    /// <summary>
    /// Collapses closed InfoBars so parent StackPanel Spacing does not add uneven trailing whitespace,
    /// and automatically closes any open InfoBar after 3 seconds.
    /// </summary>
    public static void BindInfoBars(params InfoBar[] bars)
    {
        foreach (var bar in bars)
        {
            bar.Visibility = bar.IsOpen ? Visibility.Visible : Visibility.Collapsed;

            void ResetAutoClose(InfoBar ib)
            {
                if (!InfoBarTimers.TryGetValue(ib, out var timer))
                {
                    var dq = ib.DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
                    if (dq is null) return;
                    timer = dq.CreateTimer();
                    timer.Interval = TimeSpan.FromSeconds(3);
                    timer.IsRepeating = false;
                    timer.Tick += (_, _) => ib.IsOpen = false;
                    InfoBarTimers.Add(ib, timer);
                }

                timer.Stop();
                if (ib.IsOpen)
                    timer.Start();
            }

            bar.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (sender, _) =>
            {
                if (sender is InfoBar ib)
                {
                    ib.Visibility = ib.IsOpen ? Visibility.Visible : Visibility.Collapsed;
                    ResetAutoClose(ib);
                }
            });

            bar.RegisterPropertyChangedCallback(InfoBar.MessageProperty, (sender, _) =>
            {
                if (sender is InfoBar { IsOpen: true } ib)
                    ResetAutoClose(ib);
            });

            if (bar.IsOpen)
                ResetAutoClose(bar);
        }
    }

    public static void SyncNonEmptyVisibility(Panel panel)
    {
        panel.Visibility = panel.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
