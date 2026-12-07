using System.ComponentModel;
using DeltaCrafter.App.ViewModels;
using DeltaCrafter.Core.L0;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DeltaCrafter.App.Controls;

/// <summary>总览页设施卡视图。按工位枚举同步顶部信号条与进度条颜色，并随运行阶段高亮可领取/需人工态。</summary>
public sealed partial class FacilityCard : UserControl
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
        nameof(Model), typeof(FacilityCardModel), typeof(FacilityCard),
        new PropertyMetadata(null, OnModelChanged));

    private FacilityCardModel? _subscribed;

    public FacilityCard()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Attach(Model);
            SyncVisualStates();
        };
        Unloaded += (_, _) => Detach();
    }

    public FacilityCardModel? Model
    {
        get => (FacilityCardModel?)GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    private static void OnModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var card = (FacilityCard)d;
        card.Attach(e.NewValue as FacilityCardModel);
        card.SyncVisualStates();
    }

    private void Attach(FacilityCardModel? model)
    {
        if (ReferenceEquals(_subscribed, model)) return;
        Detach();
        _subscribed = model;
        if (_subscribed is not null)
            _subscribed.PropertyChanged += OnModelPropertyChanged;
    }

    private void Detach()
    {
        if (_subscribed is not null)
        {
            _subscribed.PropertyChanged -= OnModelPropertyChanged;
            _subscribed = null;
        }
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FacilityCardModel.Phase) or "")
            SyncPhaseState();
    }

    private void SyncVisualStates()
    {
        if (Model is not null)
            VisualStateManager.GoToState(this, Model.Key.ToString(), false);
        SyncPhaseState();
    }

    private void SyncPhaseState()
    {
        string state = Model?.Phase switch
        {
            FacilityPhase.ReadyToCollect => "PhaseReady",
            FacilityPhase.NeedsManual => "PhaseManual",
            _ => "PhaseNormal",
        };
        VisualStateManager.GoToState(this, state, false);
    }
}
