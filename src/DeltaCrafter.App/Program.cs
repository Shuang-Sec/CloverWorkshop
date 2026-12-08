using DeltaCrafter.App.Services;
using DeltaCrafter.Core.L1;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace DeltaCrafter.App;

/// <summary>
/// 自定义入口:单实例守卫。重复启动(含开机自启与手动双击并发)一律把激活
/// 重定向给已运行实例并退出,避免两个进程同时驱动游戏。
/// </summary>
public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        string? dataDir;
        try
        {
            dataDir = AppDataBrick.ParseDataDirArg(args);
        }
        catch (Exception ex)
        {
            Win32Dialogs.FatalError("四叶工坊 (DeltaCrafter-Fixed) 参数无效", ex.Message);
            return 1;
        }
        string instanceKey = AppDataBrick.ResolveSingleInstanceKey(dataDir);
        var mainInstance = AppInstance.FindOrRegisterForKey(instanceKey);
        if (!mainInstance.IsCurrent)
        {
            var activationArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
            mainInstance.RedirectActivationToAsync(activationArgs).AsTask().GetAwaiter().GetResult();
            return 0;
        }

        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
        return 0;
    }
}
