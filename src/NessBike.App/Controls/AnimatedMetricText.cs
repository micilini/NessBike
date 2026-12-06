using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace NessBike.App.Controls;

/// <summary>Interpolates only between already-earned totals; reset and paused states show exact values immediately.</summary>
public sealed class AnimatedMetricText : TextBlock
{
    private static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("en-US");
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double?),
        typeof(AnimatedMetricText), new PropertyMetadata(null, OnValueChanged));
    public static readonly DependencyProperty NumberFormatProperty = DependencyProperty.Register(nameof(NumberFormat), typeof(string),
        typeof(AnimatedMetricText), new PropertyMetadata("0.000", OnFormatChanged));
    public static readonly DependencyProperty ShouldAnimateProperty = DependencyProperty.Register(nameof(ShouldAnimate), typeof(bool),
        typeof(AnimatedMetricText), new PropertyMetadata(false, OnAnimationChanged));
    private static readonly DependencyProperty DisplayValueProperty = DependencyProperty.Register("DisplayValue", typeof(double),
        typeof(AnimatedMetricText), new PropertyMetadata(0d, OnDisplayChanged));

    public double? Value { get => (double?)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string NumberFormat { get => (string)GetValue(NumberFormatProperty); set => SetValue(NumberFormatProperty, value); }
    public bool ShouldAnimate { get => (bool)GetValue(ShouldAnimateProperty); set => SetValue(ShouldAnimateProperty, value); }

    private static void OnValueChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var text = (AnimatedMetricText)sender;
        if (text.ShouldAnimate && args.OldValue is double old && args.NewValue is double next && next > old)
        {
            text.BeginAnimation(DisplayValueProperty, new DoubleAnimation
            {
                From = (double)text.GetValue(DisplayValueProperty), To = next,
                Duration = TimeSpan.FromMilliseconds(320),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
            return;
        }
        text.Snap();
    }

    private void Snap()
    {
        BeginAnimation(DisplayValueProperty, null);
        SetCurrentValue(DisplayValueProperty, Value ?? 0);
        RefreshText();
    }

    private void RefreshText() => Text = Value.HasValue
        ? ((double)GetValue(DisplayValueProperty)).ToString(NumberFormat, DisplayCulture) : "—";
    private static void OnFormatChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) => ((AnimatedMetricText)sender).RefreshText();
    private static void OnDisplayChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) => ((AnimatedMetricText)sender).RefreshText();
    private static void OnAnimationChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    { if (!(bool)args.NewValue) ((AnimatedMetricText)sender).Snap(); }
}
