using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Serilog.Events;

namespace DeltaCrafter.App.Controls;

/// <summary>运行日志等级胶囊控件，以 VisualState + ThemeResource 保障深浅/高对比度实时刷新。</summary>
public sealed partial class LogLevelBadge : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(LogLevelBadge), new PropertyMetadata(""));

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(LogEventLevel), typeof(LogLevelBadge),
        new PropertyMetadata(LogEventLevel.Information, OnLevelChanged));

    public LogLevelBadge()
    {
        InitializeComponent();
        Loaded += (_, _) => SyncState();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public LogEventLevel Level
    {
        get => (LogEventLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    private static void OnLevelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((LogLevelBadge)d).SyncState();

    private void SyncState()
    {
        string state = Level switch
        {
            >= LogEventLevel.Error => "Error",
            LogEventLevel.Warning => "Warning",
            LogEventLevel.Information => "Info",
            _ => "Debug",
        };
        VisualStateManager.GoToState(this, state, false);
    }
}
