using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DeltaCrafter.App.Controls;

/// <summary>遥测 KPI 磁贴的语义视觉色调（驱动 VisualState）。</summary>
public enum TelemetryTone { Neutral, Muted, Gold, Ruby, Emerald }

/// <summary>总览页四联 G.T.I. 遥测 KPI 磁贴控件。</summary>
public sealed partial class TelemetryTile : UserControl
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(TelemetryTile), new PropertyMetadata(""));

    public static readonly DependencyProperty ValueTextProperty = DependencyProperty.Register(
        nameof(ValueText), typeof(string), typeof(TelemetryTile), new PropertyMetadata(""));

    public static readonly DependencyProperty SubtextProperty = DependencyProperty.Register(
        nameof(Subtext), typeof(string), typeof(TelemetryTile), new PropertyMetadata(""));

    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(
        nameof(Tone), typeof(TelemetryTone), typeof(TelemetryTile),
        new PropertyMetadata(TelemetryTone.Neutral, OnToneChanged));

    public TelemetryTile()
    {
        InitializeComponent();
        Loaded += (_, _) => SyncTone();
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string ValueText
    {
        get => (string)GetValue(ValueTextProperty);
        set => SetValue(ValueTextProperty, value);
    }

    public string Subtext
    {
        get => (string)GetValue(SubtextProperty);
        set => SetValue(SubtextProperty, value);
    }

    public TelemetryTone Tone
    {
        get => (TelemetryTone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    private static void OnToneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((TelemetryTile)d).SyncTone();

    private void SyncTone() => VisualStateManager.GoToState(this, Tone.ToString(), false);
}
