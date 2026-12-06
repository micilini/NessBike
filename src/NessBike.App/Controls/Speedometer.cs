using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NessBike.App.Controls;

/// <summary>A vector instrument. The numeric speed and needle share one animated presentation value.</summary>
public sealed class Speedometer : FrameworkElement
{
    public static readonly DependencyProperty SpeedProperty = DependencyProperty.Register(
        nameof(Speed), typeof(double?), typeof(Speedometer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnSpeedChanged));
    public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(
        nameof(Caption), typeof(string), typeof(Speedometer),
        new FrameworkPropertyMetadata("Not calibrated", FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty NeedleProperty = DependencyProperty.Register(
        "Needle", typeof(double), typeof(Speedometer),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(255, 139, 94));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(141, 157, 170));
    private static readonly Brush Track = new SolidColorBrush(Color.FromRgb(44, 57, 69));
    private static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("en-US");
    private static readonly Point Hub = new(310, 272);

    public double? Speed { get => (double?)GetValue(SpeedProperty); set => SetValue(SpeedProperty, value); }
    public string Caption { get => (string)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }

    private static void OnSpeedChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var gauge = (Speedometer)sender;
        double target = args.NewValue is double value && double.IsFinite(value) ? Math.Max(0, value) : 0;
        if (target == 0)
        {
            gauge.BeginAnimation(NeedleProperty, null);
            gauge.SetCurrentValue(NeedleProperty, 0d);
            return;
        }
        gauge.BeginAnimation(NeedleProperty, new DoubleAnimation
        {
            From = (double)gauge.GetValue(NeedleProperty), To = target,
            Duration = TimeSpan.FromMilliseconds(700),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        double scale = Math.Min(ActualWidth / 620, ActualHeight / 448);
        if (scale <= 0) return;
        drawing.PushTransform(new TranslateTransform((ActualWidth - 620 * scale) / 2, (ActualHeight - 448 * scale) / 2));
        drawing.PushTransform(new ScaleTransform(scale, scale));
        var halo = new RadialGradientBrush(Color.FromRgb(28, 39, 48), Color.FromRgb(16, 23, 30))
        { RadiusX = .5, RadiusY = .5 };
        drawing.DrawEllipse(halo, null, Hub, 255, 255);
        DrawArc(drawing, 244, 150, 240, new Pen(Track, 2));
        DrawArc(drawing, 231, 150, 240, new Pen(Track, 7));
        double displayedSpeed = (double)GetValue(NeedleProperty);
        double maximum = Math.Max(60, Math.Ceiling(displayedSpeed / 10) * 10);
        double needle = Math.Clamp(displayedSpeed / maximum, 0, 1);
        if (needle > 0) DrawArc(drawing, 231, 150, 240 * needle, new Pen(Accent, 7));
        DrawTicks(drawing, maximum);
        DrawNeedle(drawing, 150 + 240 * needle);
        DrawLabel(drawing, "SPEED", new Point(310, 190), 12, Muted);
        DrawLabel(drawing, Speed.HasValue ? displayedSpeed.ToString("0.0", DisplayCulture) : "—", new Point(310, 293), 79, Brushes.White, true);
        DrawLabel(drawing, "km/h", new Point(310, 380), 17, Muted);
        DrawLabel(drawing, Caption, new Point(310, 414), 13, Muted);
        drawing.Pop();
        drawing.Pop();
    }

    private void DrawTicks(DrawingContext drawing, double maximum)
    {
        for (int tick = 0; tick <= 60; tick++)
        {
            double angle = 150 + tick * 4;
            bool major = tick % 10 == 0;
            bool middle = tick % 5 == 0;
            drawing.DrawLine(new Pen(major ? Brushes.White : Muted, major ? 2.5 : 1),
                At(219, angle), At(major ? 198 : middle ? 205 : 212, angle));
            if (major) DrawLabel(drawing, (maximum * tick / 60).ToString("0", DisplayCulture),
                At(175, angle) - new Vector(0, 12), 20, Brushes.White);
        }
    }

    private static void DrawNeedle(DrawingContext drawing, double angle)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(At(183, angle), true, true);
            path.LineTo(At(8, angle + 90), true, false);
            path.LineTo(At(22, angle + 180), true, false);
            path.LineTo(At(8, angle - 90), true, false);
        }
        geometry.Freeze();
        drawing.DrawGeometry(Accent, null, geometry);
        drawing.DrawEllipse(new SolidColorBrush(Color.FromRgb(21, 30, 39)), new Pen(Accent, 2), Hub, 12, 12);
        drawing.DrawEllipse(Accent, null, Hub, 3, 3);
    }

    private static Point At(double radius, double degrees)
    {
        double radians = degrees * Math.PI / 180;
        return new(Hub.X + Math.Cos(radians) * radius, Hub.Y + Math.Sin(radians) * radius);
    }

    private static void DrawArc(DrawingContext drawing, double radius, double start, double sweep, Pen pen)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(At(radius, start), false, false);
            path.ArcTo(At(radius, start + sweep), new Size(radius, radius), 0, sweep > 180,
                SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        drawing.DrawGeometry(null, pen, geometry);
    }

    private void DrawLabel(DrawingContext drawing, string value, Point topCenter, double size, Brush brush, bool numeric = false)
    {
        var text = new FormattedText(value, DisplayCulture, FlowDirection.LeftToRight,
            new Typeface(numeric ? "Bahnschrift" : "Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawing.DrawText(text, new Point(topCenter.X - text.Width / 2, topCenter.Y));
    }
}
