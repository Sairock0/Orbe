using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Orbe.Input;

namespace Orbe.UI;

/// <summary>Anillo que se cierra sobre el puntero al saltar de pantalla, para encontrarlo desde el sofá.</summary>
internal sealed class CursorHighlight : Window
{
    private const double Size = 260;
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly Ellipse _ring;

    public CursorHighlight()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        IsHitTestVisible = false;
        _ring = new Ellipse
        {
            Width = 100, Height = 100, StrokeThickness = 6, Stroke = new SolidColorBrush(Color.FromRgb(0x8F, 0xB8, 0xD8)),
            RenderTransform = _scale, RenderTransformOrigin = new Point(0.5, 0.5), Opacity = 0
        };
        Content = new Viewbox { Child = new Grid { Width = 110, Height = 110, Children = { _ring } } };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        const int exStyle = -20, transparent = 0x20, toolWindow = 0x80, noActivate = 0x08000000;
        var hwnd = new WindowInteropHelper(this).Handle;
        _ = Native.SetWindowLongW(hwnd, exStyle, Native.GetWindowLongW(hwnd, exStyle) | transparent | toolWindow | noActivate);
    }

    public void Play(int x, int y, double scale)
    {
        Show();
        const uint noActivate = 0x10, showWindow = 0x40;
        var size = (int)(Size * scale);
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, -1, x - size / 2, y - size / 2, size, size, noActivate | showWindow);

        var duration = TimeSpan.FromMilliseconds(700);
        var shrink = new DoubleAnimation(1, 0.2, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var fade = new DoubleAnimation(1, 0, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        fade.Completed += (_, _) => { if (_ring.Opacity == 0) Hide(); };
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);
        _ring.BeginAnimation(OpacityProperty, fade);
    }
}
