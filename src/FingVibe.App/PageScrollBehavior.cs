using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace FingVibe.App;

public static class PageScrollBehavior
{
    private const string GutterAppliedResourceKey = "PageScrollBehaviorGutterApplied";
    private const string OriginalPaddingResourceKey = "PageScrollBehaviorOriginalPaddingRight";
    private const string ThumbMinWidthResourceKey = "ScrollBarVerticalThumbMinWidth";
    private const double NarrowViewportThreshold = 520;

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(PageScrollBehavior),
        new PropertyMetadata(false, IsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) =>
        (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) =>
        element.SetValue(IsEnabledProperty, value);

    private static void IsEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement element) return;

        element.Loaded -= PageRoot_Loaded;
        if (args.NewValue is true)
        {
            if (element is ScrollViewer scrollViewer)
            {
                ReserveGutter(scrollViewer);
                scrollViewer.SizeChanged -= PageScrollViewer_SizeChanged;
                scrollViewer.SizeChanged += PageScrollViewer_SizeChanged;
            }
            element.Loaded += PageRoot_Loaded;
        }
    }

    private static void PageRoot_Loaded(object sender, RoutedEventArgs args)
    {
        var element = (FrameworkElement)sender;
        element.Loaded -= PageRoot_Loaded;
        if (element is Control control)
            control.ApplyTemplate();

        if (element is ScrollViewer scrollViewer)
            ReserveGutter(scrollViewer);
        else
            ReserveOwnedScrollViewer(element);

        ApplyNativeIndicatorWidth(element, false);
    }

    private static bool ReserveOwnedScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer scrollViewer)
        {
            ReserveGutter(scrollViewer);
            return true;
        }

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            if (ReserveOwnedScrollViewer(VisualTreeHelper.GetChild(root, index)))
                return true;
        }

        return false;
    }

    private static void ReserveGutter(ScrollViewer scrollViewer)
    {
        if (!scrollViewer.Resources.TryGetValue(GutterAppliedResourceKey, out _))
        {
            var margin = scrollViewer.Margin;
            scrollViewer.Margin = new Thickness(
                margin.Left, margin.Top, margin.Right - 8, margin.Bottom);
            var padding = scrollViewer.Padding;
            scrollViewer.Resources[OriginalPaddingResourceKey] = padding.Right;
            scrollViewer.Resources[GutterAppliedResourceKey] = true;
        }

        scrollViewer.SizeChanged -= PageScrollViewer_SizeChanged;
        scrollViewer.SizeChanged += PageScrollViewer_SizeChanged;
        UpdateGutterPadding(scrollViewer);
        scrollViewer.Resources[ThumbMinWidthResourceKey] = 10d;
    }

    private static void PageScrollViewer_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        UpdateGutterPadding((ScrollViewer)sender);
    }

    private static void UpdateGutterPadding(ScrollViewer scrollViewer)
    {
        var originalPadding = (double)scrollViewer.Resources[OriginalPaddingResourceKey];
        var gutterPadding = scrollViewer.ActualWidth < NarrowViewportThreshold ? 8 : 24;
        var padding = scrollViewer.Padding;
        scrollViewer.Padding = new Thickness(
            padding.Left, padding.Top, originalPadding + gutterPadding, padding.Bottom);
    }

    private static void ApplyNativeIndicatorWidth(DependencyObject root, bool insideScrollViewer)
    {
        if (root is ScrollViewer && insideScrollViewer ||
            root is ScrollContentPresenter)
        {
            return;
        }

        if (root is ScrollBar scrollBar)
            scrollBar.ApplyTemplate();

        if (root is FrameworkElement { Name: "VerticalPanningThumb" } indicator)
        {
            // WinUI hardcodes its resting indicator to 2px rather than exposing a resource.
            indicator.Width = 4;
            return;
        }

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            ApplyNativeIndicatorWidth(child, insideScrollViewer || root is ScrollViewer);
        }
    }
}
