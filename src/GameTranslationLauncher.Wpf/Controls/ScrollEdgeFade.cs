using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GameTranslationLauncher.Wpf.Controls;

/// <summary>
/// Làm mờ mép trên/dưới của danh sách cuộn khi còn nội dung phía đó, để người dùng biết còn có thể cuộn.
/// </summary>
public static class ScrollEdgeFade
{
    private const double FadePixels = 36;

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(ScrollEdgeFade), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not FrameworkElement host)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            host.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrollChanged));
        }
        else
        {
            host.RemoveHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrollChanged));
            host.OpacityMask = null;
        }
    }

    private static void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        var host = (FrameworkElement)sender;
        if (e.OriginalSource is not ScrollViewer viewer || host.ActualHeight <= 0)
        {
            return;
        }

        var fadeTop = viewer.VerticalOffset > 0.5;
        var fadeBottom = viewer.VerticalOffset < viewer.ScrollableHeight - 0.5;
        if (!fadeTop && !fadeBottom)
        {
            host.OpacityMask = null;
            return;
        }

        var edge = Math.Min(0.45, FadePixels / host.ActualHeight);
        var mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        mask.GradientStops.Add(new GradientStop(fadeTop ? Colors.Transparent : Colors.Black, 0));
        mask.GradientStops.Add(new GradientStop(Colors.Black, edge));
        mask.GradientStops.Add(new GradientStop(Colors.Black, 1 - edge));
        mask.GradientStops.Add(new GradientStop(fadeBottom ? Colors.Transparent : Colors.Black, 1));
        mask.Freeze();
        host.OpacityMask = mask;
    }
}
