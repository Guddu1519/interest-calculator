using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace InterestCalculatorNative;

public static class FieldValidation
{
    private sealed class InvalidState
    {
        public bool IsInvalid;
        public bool BorderTouched;
        public Func<bool>? Validator;
    }

    private static readonly ConditionalWeakTable<Control, InvalidState> _states = new();
    private static readonly SolidColorBrush ErrorBorderLight = new(Windows.UI.Color.FromArgb(255, 220, 38, 38));  // #DC2626
    private static readonly SolidColorBrush ErrorBorderDark = new(Windows.UI.Color.FromArgb(255, 248, 113, 113));  // #F87171

    private static readonly string[] FocusedBorderKeys =
    [
        "TextControlBorderBrush",
        "TextControlBorderBrushPointerOver",
        "TextControlBorderBrushFocused",
        "TextControlElevationBorderBrush",
        "TextControlElevationBorderFocusedBrush",
        "ComboBoxBorderBrush",
        "ComboBoxBorderBrushPointerOver",
        "ComboBoxBorderBrushPressed"
    ];

    private static Brush GetErrorBrush(Control control) =>
        control.ActualTheme == ElementTheme.Dark ? ErrorBorderDark : ErrorBorderLight;

    private static void SetResourceBrushes(Control control, Brush? brush)
    {
        foreach (var key in FocusedBorderKeys)
        {
            if (brush is not null)
                control.Resources[key] = brush;
            else
                control.Resources.Remove(key);
        }
    }

    private static Border? FindInnerBorderElement(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Border b && b.Name == "BorderElement")
                return b;
            var found = FindInnerBorderElement(child);
            if (found is not null) return found;
        }
        return null;
    }

    private static void ApplyErrorVisual(Control control)
    {
        var errBrush = GetErrorBrush(control);
        SetResourceBrushes(control, errBrush);
        control.BorderBrush = errBrush;
        control.BorderThickness = new Thickness(1.5);

        // Directly override the template's inner BorderElement so WinUI's Focused VisualState
        // (which normally forces blue #005A9E / #76B9ED) cannot mask the red validation border!
        var inner = FindInnerBorderElement(control);
        if (inner is not null)
        {
            inner.BorderBrush = errBrush;
            inner.BorderThickness = new Thickness(1.5);
        }
    }

    private static void RestoreNormalVisual(Control control)
    {
        SetResourceBrushes(control, null);
        // Never call inner.ClearValue(...) — that destroys WinUI's TemplateBinding and makes
        // borders disappear permanently! Restore the active theme's normal 1 DIP border explicitly.
        var normalBrush = App.ThemeBrush(control, "AppBorderStrongBrush");
        control.BorderBrush = normalBrush;
        control.BorderThickness = new Thickness(1);

        var inner = FindInnerBorderElement(control);
        if (inner is not null)
        {
            inner.BorderBrush = normalBrush;
            inner.BorderThickness = new Thickness(1);
        }
    }

    private static void EnsureHooks(Control control, InvalidState state)
    {
        control.GotFocus += (_, _) =>
        {
            if (!state.IsInvalid) return;
            // Re-apply after VisualState transition on focus
            control.DispatcherQueue.TryEnqueue(() => { if (state.IsInvalid) ApplyErrorVisual(control); });
        };
        control.LostFocus += (_, _) =>
        {
            if (!state.IsInvalid) return;
            control.DispatcherQueue.TryEnqueue(() => { if (state.IsInvalid) ApplyErrorVisual(control); });
        };
        control.PointerEntered += (_, _) =>
        {
            if (state.IsInvalid) ApplyErrorVisual(control);
        };
        control.PointerExited += (_, _) =>
        {
            if (state.IsInvalid) ApplyErrorVisual(control);
        };

        if (control is TextBox box)
        {
            box.TextChanged += (_, _) =>
            {
                if (!state.IsInvalid) return;
                if (state.Validator is not null && !state.Validator())
                {
                    ApplyErrorVisual(control);
                    return;
                }
                Clear(control);
            };
        }
    }

    public static void MarkInvalid(Control control, Func<bool>? isValid = null)
    {
        if (!_states.TryGetValue(control, out var state))
        {
            state = new InvalidState();
            _states.Add(control, state);
            EnsureHooks(control, state);
        }
        state.IsInvalid = true;
        state.BorderTouched = true;
        state.Validator = isValid;
        ApplyErrorVisual(control);
        control.DispatcherQueue.TryEnqueue(() => { if (state.IsInvalid) ApplyErrorVisual(control); });
    }

    public static void Clear(Control control)
    {
        if (!_states.TryGetValue(control, out var state))
            return; // Never touch controls that were never marked invalid!

        var wasTouched = state.IsInvalid || state.BorderTouched;
        state.IsInvalid = false;
        state.BorderTouched = false;
        state.Validator = null;
        if (wasTouched)
            RestoreNormalVisual(control);
    }

    public static void ClearAll(params Control?[] controls)
    {
        foreach (var c in controls)
            if (c is not null) Clear(c);
    }

    public static void FocusFirst(Control? control)
    {
        if (control is null) return;
        control.StartBringIntoView();
        control.Focus(FocusState.Programmatic);
        if (_states.TryGetValue(control, out var state) && state.IsInvalid)
            control.DispatcherQueue.TryEnqueue(() => { if (state.IsInvalid) ApplyErrorVisual(control); });
    }

    public static string BuildMessage(IReadOnlyList<string> missing, IReadOnlyList<string> invalid)
    {
        var parts = new List<string>(2);
        if (missing.Count > 0)
            parts.Add($"Missing: {string.Join(", ", missing)}.");
        if (invalid.Count > 0)
            parts.Add($"Invalid: {string.Join(", ", invalid)}.");
        return string.Join(" ", parts);
    }
}
