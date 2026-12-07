using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace DeltaCrafter.App.Controls;

/// <summary>
/// 轻量零依赖自适应换行面板：按行水平排列可见子元素，超出可用宽度时自动折行，
/// 同行元素垂直居中对齐。解决窄窗与高 DPI 下按钮栏、能力胶囊与筛选工具条水平裁切问题。
/// </summary>
public sealed class WrapPanel : Panel
{
    public static readonly DependencyProperty HorizontalSpacingProperty = DependencyProperty.Register(
        nameof(HorizontalSpacing), typeof(double), typeof(WrapPanel),
        new PropertyMetadata(8.0, OnSpacingChanged));

    public static readonly DependencyProperty VerticalSpacingProperty = DependencyProperty.Register(
        nameof(VerticalSpacing), typeof(double), typeof(WrapPanel),
        new PropertyMetadata(8.0, OnSpacingChanged));

    public double HorizontalSpacing
    {
        get => (double)GetValue(HorizontalSpacingProperty);
        set => SetValue(HorizontalSpacingProperty, value);
    }

    public double VerticalSpacing
    {
        get => (double)GetValue(VerticalSpacingProperty);
        set => SetValue(VerticalSpacingProperty, value);
    }

    private static void OnSpacingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((WrapPanel)d).InvalidateMeasure();

    protected override Size MeasureOverride(Size availableSize)
    {
        double maxWidth = availableSize.Width;
        double hGap = Math.Max(0, HorizontalSpacing);
        double vGap = Math.Max(0, VerticalSpacing);

        double lineWidth = 0;
        double lineHeight = 0;
        double totalWidth = 0;
        double totalHeight = 0;
        bool hasAny = false;

        foreach (UIElement child in Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Measure(new Size(maxWidth, double.PositiveInfinity));
            Size desired = child.DesiredSize;

            if (lineWidth > 0 && !double.IsInfinity(maxWidth) && lineWidth + hGap + desired.Width > maxWidth)
            {
                totalWidth = Math.Max(totalWidth, lineWidth);
                totalHeight += lineHeight + vGap;
                lineWidth = desired.Width;
                lineHeight = desired.Height;
            }
            else
            {
                lineWidth = lineWidth > 0 ? lineWidth + hGap + desired.Width : desired.Width;
                lineHeight = Math.Max(lineHeight, desired.Height);
            }
            hasAny = true;
        }

        if (!hasAny) return new Size(0, 0);

        totalWidth = Math.Max(totalWidth, lineWidth);
        totalHeight += lineHeight;
        return new Size(
            double.IsInfinity(maxWidth) ? totalWidth : Math.Min(totalWidth, maxWidth),
            totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double maxWidth = finalSize.Width;
        double hGap = Math.Max(0, HorizontalSpacing);
        double vGap = Math.Max(0, VerticalSpacing);

        var row = new List<UIElement>(Children.Count);
        double lineWidth = 0;
        double lineHeight = 0;
        double y = 0;

        foreach (UIElement child in Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            Size desired = child.DesiredSize;

            if (row.Count > 0 && lineWidth + hGap + desired.Width > maxWidth)
            {
                ArrangeRow(row, y, lineHeight, hGap);
                y += lineHeight + vGap;
                row.Clear();
                lineWidth = 0;
                lineHeight = 0;
            }

            row.Add(child);
            lineWidth = lineWidth > 0 ? lineWidth + hGap + desired.Width : desired.Width;
            lineHeight = Math.Max(lineHeight, desired.Height);
        }

        if (row.Count > 0)
            ArrangeRow(row, y, lineHeight, hGap);

        return finalSize;
    }

    private static void ArrangeRow(List<UIElement> row, double y, double rowHeight, double hGap)
    {
        double x = 0;
        foreach (UIElement child in row)
        {
            Size desired = child.DesiredSize;
            double offsetY = Math.Max(0, (rowHeight - desired.Height) / 2.0);
            child.Arrange(new Rect(x, y + offsetY, desired.Width, desired.Height));
            x += desired.Width + hGap;
        }
    }
}
