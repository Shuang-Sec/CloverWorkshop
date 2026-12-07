using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Serilog;

namespace DeltaCrafter.App.Services;

/// <summary>
/// 托盘图标与菜单。应用的常驻形态:窗口关闭只是隐藏,调度循环继续;
/// 真正退出仅经托盘「退出」。若系统任务栏尚未就绪或不支持某些 Shell 接口,
/// 优雅降级为无托盘模式并记录日志,绝不让辅助托盘阻断主窗口启动。
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly TaskbarIcon? _icon;

    /// <summary>托盘图标是否成功注册到系统通知区。为 false 时关闭按钮不应隐藏窗口。</summary>
    public bool IsAvailable => _icon is not null;

    public TrayService(MainWindow window, Action runNow, Action exit, ILogger? log = null)
    {
        if (TryCreate(window, runNow, exit, ContextMenuMode.SecondWindow, out var icon, out var firstError))
        {
            _icon = icon;
            return;
        }

        if (firstError is NotImplementedException)
        {
            log?.Warning(firstError, "托盘菜单 SecondWindow 模式在当前系统环境不受支持，自动回退 PopupMenu。");
            if (TryCreate(window, runNow, exit, ContextMenuMode.PopupMenu, out icon, out var fallbackError))
            {
                _icon = icon;
                return;
            }
            firstError = fallbackError;
        }

        log?.Warning(firstError, "系统托盘图标创建失败，将保持主窗口运行（关闭窗口时直接退出）。");
        _icon = null;
    }

    private static bool TryCreate(
        MainWindow window, Action runNow, Action exit, ContextMenuMode mode,
        out TaskbarIcon? created, out Exception? error)
    {
        TaskbarIcon? icon = null;
        try
        {
            icon = new TaskbarIcon
            {
                ToolTipText = "洲鼠工坊 · DeltaRat Forge",
                IconSource = new BitmapImage(new Uri("ms-appx:///Assets/AppIcon.ico")),
                ContextMenuMode = mode,
                LeftClickCommand = new RelayCommand(window.RestoreFromTray),
                NoLeftClickDelay = true,
            };
            icon.ContextFlyout = BuildFlyout(window, runNow, exit);
            icon.ForceCreate();
            created = icon;
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            try { icon?.Dispose(); } catch { /* 清理失败不覆盖根因异常 */ }
            created = null;
            error = ex;
            return false;
        }
    }

    private static MenuFlyout BuildFlyout(MainWindow window, Action runNow, Action exit)
    {
        var flyout = new MenuFlyout();
        var open = new MenuFlyoutItem { Text = "打开洲鼠工坊" };
        open.Click += (_, _) => window.RestoreFromTray();
        var run = new MenuFlyoutItem { Text = "立即开始制造" };
        run.Click += (_, _) => runNow();
        var quit = new MenuFlyoutItem { Text = "退出" };
        quit.Click += (_, _) => exit();
        flyout.Items.Add(open);
        flyout.Items.Add(run);
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(quit);
        return flyout;
    }

    public void Dispose()
    {
        if (_icon is null) return;
        // SecondWindow 会先关闭承载右键菜单的隐藏窗口再删除托盘图标；退出正处于该窗口
        // 的点击回调中，因此先同步隐藏图标，避免窗口收尾期间通知区仍显示残影。
        _icon.Visibility = Visibility.Collapsed;
        _icon.Dispose();
    }
}
