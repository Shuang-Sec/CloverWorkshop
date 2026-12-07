using DeltaCrafter.Core.L0;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DeltaCrafter.App.Controls;

/// <summary>特勤处四工位专属彩色圆角图标徽章，按 FacilityKey 自动切换视觉色标与字形。</summary>
public sealed partial class FacilityIconBadge : UserControl
{
    public static readonly DependencyProperty FacilityKeyProperty = DependencyProperty.Register(
        nameof(FacilityKey), typeof(FacilityKey), typeof(FacilityIconBadge),
        new PropertyMetadata(FacilityKey.TechCenter, OnFacilityKeyChanged));

    public FacilityIconBadge()
    {
        InitializeComponent();
        Loaded += (_, _) => GoToFacilityState(false);
    }

    public FacilityKey FacilityKey
    {
        get => (FacilityKey)GetValue(FacilityKeyProperty);
        set => SetValue(FacilityKeyProperty, value);
    }

    private static void OnFacilityKeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((FacilityIconBadge)d).GoToFacilityState(false);

    private void GoToFacilityState(bool useTransitions) =>
        VisualStateManager.GoToState(this, FacilityKey.ToString(), useTransitions);
}
