using DeltaCrafter.Core.L0;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DeltaCrafter.App.Controls;

/// <summary>3×3 安全箱微缩格阵控件，按 FilledCount 亮起对应占用格。</summary>
public sealed partial class SafeBoxBadge : UserControl
{
    public static readonly DependencyProperty FilledCountProperty = DependencyProperty.Register(
        nameof(FilledCount), typeof(int), typeof(SafeBoxBadge),
        new PropertyMetadata(0, OnFilledCountChanged));

    private readonly Border[] _fills;

    public SafeBoxBadge()
    {
        InitializeComponent();
        _fills = [Fill0, Fill1, Fill2, Fill3, Fill4, Fill5, Fill6, Fill7, Fill8];
        Loaded += (_, _) => UpdateCells();
    }

    public int FilledCount
    {
        get => (int)GetValue(FilledCountProperty);
        set => SetValue(FilledCountProperty, value);
    }

    private static void OnFilledCountChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((SafeBoxBadge)d).UpdateCells();

    private void UpdateCells()
    {
        var occupied = DashboardPresentation.SummarizeSafeBoxOccupancy(FilledCount);
        for (int i = 0; i < _fills.Length; i++)
            _fills[i].Visibility = occupied[i] ? Visibility.Visible : Visibility.Collapsed;
    }
}
