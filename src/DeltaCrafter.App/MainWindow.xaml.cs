using System.Runtime.InteropServices;
using DeltaCrafter.App.Pages;
using DeltaCrafter.App.Services;
using DeltaCrafter.App.ViewModels;
using DeltaCrafter.Core.L0;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace DeltaCrafter.App;

/// <summary>
/// 应用壳:Mica 背景 + 自定义标题栏 + 左侧导航（含一键深浅主题切换）。
/// 关闭按钮默认最小化到托盘(CloseToTray 设置),真正退出只经 RequestExit(托盘菜单)。
/// </summary>
public sealed partial class MainWindow : Window
{
    private static readonly string RawVersion =
        System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(
            typeof(MainWindow).Assembly)?.InformationalVersion ?? "0.0.0";

    public ShellViewModel Shell { get; }
    public string BrandTitle { get; } = "四叶工坊 · Clover Workshop";
    public string VersionTag { get; } = $"v{RawVersion}";
    public string WindowTitle { get; } = $"四叶工坊 · Clover Workshop v{RawVersion}";
    private bool _exitRequested;

    public MainWindow()
    {
        Shell = AppHost.Current.ShellVm;
        InitializeComponent();

        Title = WindowTitle;
        // Mica 云母:Win11 生效;更旧系统框架自动回退纯色背景。
        SystemBackdrop = new MicaBackdrop { Kind = Microsoft.UI.Composition.SystemBackdrops.MicaKind.Base };
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        ApplyDpiAwareInitialSize();
        AppWindow.Closing += OnClosing;

        if (Content is FrameworkElement root)
        {
            root.ActualThemeChanged += (_, _) =>
            {
                TitleBarHelper.ApplyButtonColors(this);
                UpdateThemeToggleVisual();
            };
        }
        TitleBarHelper.ApplyButtonColors(this);
        UpdateThemeToggleVisual();
        SyncThemeToggleLayout(Nav.IsPaneOpen);

        Nav.SelectedItem = Nav.MenuItems[0];
    }

    public void RestoreFromTray()
    {
        AppWindow.Show();
        Activate();
    }

    /// <summary>供子页面快捷跳转至指定导航标签（如从总览页直达运行日志页）。</summary>
    public void NavigateTo(string tag)
    {
        foreach (object item in Nav.MenuItems.Concat(Nav.FooterMenuItems))
        {
            if (item is NavigationViewItem nvi && string.Equals(nvi.Tag as string, tag, StringComparison.Ordinal))
            {
                Nav.SelectedItem = nvi;
                return;
            }
        }
    }

    public void RequestExit()
    {
        _exitRequested = true;
        AppHost.Current.Shutdown();
        Application.Current.Exit();
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        if (!_exitRequested && AppHost.Current.Settings.CloseToTray && AppHost.Current.IsTrayAvailable)
        {
            e.Cancel = true;
            sender.Hide();
            return;
        }
        AppHost.Current.Shutdown();
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs e)
    {
        Type? page = ((e.SelectedItem as NavigationViewItem)?.Tag as string) switch
        {
            "overview" => typeof(OverviewPage),
            "plan" => typeof(PlanPage),
            "logs" => typeof(LogPage),
            "settings" => typeof(SettingsPage),
            _ => null,
        };
        if (page is not null && ContentFrame.CurrentSourcePageType != page)
            ContentFrame.Navigate(page);
    }

    private void OnThemeToggleClicked(object sender, RoutedEventArgs e)
    {
        bool isDark = Content is FrameworkElement root && root.ActualTheme == ElementTheme.Dark;
        AppHost.Current.ToggleLightDarkTheme(isDark);
        UpdateThemeToggleVisual();
    }

    private void OnNavPaneStateChanged(NavigationView sender, object args) =>
        SyncThemeToggleLayout(args is not NavigationViewPaneClosingEventArgs);

    private void OnNavDisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args) =>
        SyncThemeToggleLayout(sender.IsPaneOpen);

    private void SyncThemeToggleLayout(bool paneOpen)
    {
        ThemeToggleLabel.Visibility = paneOpen ? Visibility.Visible : Visibility.Collapsed;
        ThemeToggleButton.Width = paneOpen ? double.NaN : 40;
        ThemeToggleButton.HorizontalAlignment = paneOpen ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        ThemeToggleButton.HorizontalContentAlignment = paneOpen ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        ThemeToggleButton.Padding = paneOpen ? new Thickness(12, 0, 12, 0) : new Thickness(0);
    }

    private void UpdateThemeToggleVisual()
    {
        bool isDark = Content is FrameworkElement root && root.ActualTheme == ElementTheme.Dark;
        string label = isDark ? "晴日四叶（浅色）" : "星夜四叶（深色）";
        ThemeToggleLabel.Text = label;
        AutomationProperties.SetName(ThemeToggleButton, label);
        ThemeToggleIcon.Glyph = isDark ? "\uE706" : "\uE708";
    }

    private void OnTitleBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double w = e.NewSize.Width;
        VersionChip.Visibility = w >= 560 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyDpiAwareInitialSize()
    {
        nint hwnd = WindowNative.GetWindowHandle(this);
        uint dpi = hwnd != 0 ? GetDpiForWindow(hwnd) : 96u;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var (w, h) = DashboardPresentation.ComputeInitialWindowPhysicalSize(
            targetLogicalWidth: 1240,
            targetLogicalHeight: 920,
            dpi: dpi,
            workAreaWidth: area?.WorkArea.Width ?? 0,
            workAreaHeight: area?.WorkArea.Height ?? 0);
        AppWindow.Resize(new SizeInt32(w, h));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
