using DeltaCrafter.Core.L0;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DeltaCrafter.App.Controls;

/// <summary>
/// 四叶工坊 Q 版卡通伴宠「四叶（Clover）」视图。
/// 情绪原画与角标完全由 XAML VisualState + ThemeResource 控制，深浅色切换自动同步。
/// </summary>
public sealed partial class RatMascotView : UserControl
{
    public static readonly DependencyProperty MoodProperty = DependencyProperty.Register(
        nameof(Mood), typeof(RatMood), typeof(RatMascotView),
        new PropertyMetadata(RatMood.CozyIdle, OnMoodChanged));

    public RatMascotView()
    {
        InitializeComponent();
        Loaded += (_, _) => GoToMoodState(false);
    }

    public RatMood Mood
    {
        get => (RatMood)GetValue(MoodProperty);
        set => SetValue(MoodProperty, value);
    }

    private static void OnMoodChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((RatMascotView)d).GoToMoodState(true);

    private void GoToMoodState(bool useTransitions) =>
        VisualStateManager.GoToState(this, Mood.ToString(), useTransitions);
}
