using DeltaCrafter.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DeltaCrafter.App.Controls;

/// <summary>总览页设施卡视图。数据全部来自 FacilityCardModel,并按工位枚举同步进度条主题色。</summary>
public sealed partial class FacilityCard : UserControl
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
        nameof(Model), typeof(FacilityCardModel), typeof(FacilityCard),
        new PropertyMetadata(null, OnModelChanged));

    public FacilityCard()
    {
        InitializeComponent();
        Loaded += (_, _) => SyncFacilityTint();
    }

    public FacilityCardModel? Model
    {
        get => (FacilityCardModel?)GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    private static void OnModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((FacilityCard)d).SyncFacilityTint();

    private void SyncFacilityTint()
    {
        if (Model is not null)
            VisualStateManager.GoToState(this, Model.Key.ToString(), false);
    }
}
