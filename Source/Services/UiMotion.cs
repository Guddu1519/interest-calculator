using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace InterestCalculatorNative;

public static class UiMotion
{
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
        button.Content = checkStack;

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

        await Task.Delay(1400);
        if (button.IsLoaded)
        {
            button.Background = originalBg;
            button.Content = originalContent;
        }
    }

    /// <summary>
    /// Reveal an incoming status banner/card using a clip-mask wipe rather than plain fade.
    /// </summary>
    public static void RevealWithMask(FrameworkElement element)
    {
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
}
