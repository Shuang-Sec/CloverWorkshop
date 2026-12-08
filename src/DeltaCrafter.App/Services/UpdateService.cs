using DeltaCrafter.Core.L3;
using Serilog;

namespace DeltaCrafter.App.Services;

public sealed class UpdateService
{
    private readonly ILogger _log;

    public UpdateService(AppHost host, UpdateCoordinator updates, ILogger log)
    {
        _log = log.ForContext<UpdateService>();
    }

    public Task CheckOnStartupAsync()
    {
        _log.Information("四叶工坊已禁用自动覆盖更新，请前往 Shuang-Sec/CloverWorkshop 的 Releases 手动下载最新版安装包或绿色版。");
        return Task.CompletedTask;
    }

    public Task<string> CheckFromSettingsAsync() => Task.FromResult(
        "四叶工坊已停用自动覆盖更新，请从 GitHub（Shuang-Sec/CloverWorkshop）的 Releases 手动下载最新版安装包或绿色版。");
}
