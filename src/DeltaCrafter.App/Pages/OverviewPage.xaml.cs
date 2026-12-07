using DeltaCrafter.App.Services;
using DeltaCrafter.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace DeltaCrafter.App.Pages;

public sealed partial class OverviewPage : Page
{
    public OverviewViewModel Vm { get; } = AppHost.Current.OverviewVm;

    public OverviewPage()
    {
        InitializeComponent();
        Vm.ConfirmCancelAsync = ConfirmCancelAsync;
        Vm.NavigateToLogs = () => App.MainWindowRef?.NavigateTo("logs");
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        // 切回总览页时同步计划开关、流派画像、3×3 安全箱待上架队列与工位收益提示。
        Vm.RefreshState();
    }

    private async Task<bool> ConfirmCancelAsync(FacilityCardModel model)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = $"取消{model.Name}的制造?",
            Content = $"将中止「{model.ItemName}」的制造。游戏通常不返还已消耗的材料,此操作不可撤销。",
            PrimaryButtonText = "中止制造",
            CloseButtonText = "返回",
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
