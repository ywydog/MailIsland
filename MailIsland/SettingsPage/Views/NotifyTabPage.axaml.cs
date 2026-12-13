using Avalonia.Controls;
using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Models.UI;
using ClassIsland.Shared;
using FluentAvalonia.UI.Controls;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;
using MailIsland.Shared;
using MailIsland.SettingsPage.SettingsViewModels;

namespace MailIsland.SettingsPage.Views;

/// <summary>消息提醒设置页。</summary>
[Group(GlobalConstants.SettingsGroupId)]
[SettingsPageInfo("mailisland.settings.notify", "消息提醒", FluentIcons.MailAlertRegular, FluentIcons.MailAlertRegular)]
public partial class NotifyTabPage : SettingsPageBase
{
    private readonly NotifyTabViewModel _vm;

    public NotifyTabPage()
    {
        InitializeComponent();

        _vm = new NotifyTabViewModel(IAppHost.GetService<MailIslandConfigHandler>());
        DataContext = _vm;

        KeywordList.ItemsSource = _vm.Keywords;
        QuietHoursList.ItemsSource = _vm.QuietHoursPeriods;
        AddKeywordButton.Click += OnAddKeywordClick;
        AddQuietHoursButton.Click += OnAddQuietHoursClick;
        StatusText.Text = "修改后自动保存。";
        Loaded += (_, _) => _vm.RefreshDynamicState();
    }

    private void OnOpenMessageWindowSettingsClick(object? sender, RoutedEventArgs e)
    {
        var navigation = IAppHost.TryGetService<IUriNavigationService>();
        if (navigation is null)
        {
            StatusText.Text = "无法打开设置页，请重启 ClassIsland 后重试。";
            this.ShowToast(new ToastMessage(StatusText.Text)
            {
                Severity = FAInfoBarSeverity.Error
            });
            return;
        }

        navigation.NavigateWrapped(
            new Uri($"classisland://app/settings/{GlobalConstants.MessageWindowSettingsPageId}"));
    }

    private void OnAddQuietHoursClick(object? sender, RoutedEventArgs e)
    {
        _vm.AddQuietHoursPeriod();
        StatusText.Text = "已添加免打扰时段。";
        ShowToastMessage(StatusText.Text, FAInfoBarSeverity.Success);
    }

    private void OnRemoveQuietHoursClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: QuietHoursPeriodViewModel period })
        {
            _vm.RemoveQuietHoursPeriod(period);
            StatusText.Text = "已删除免打扰时段。";
            ShowToastMessage(StatusText.Text, FAInfoBarSeverity.Success);
        }
    }

    private void OnAddKeywordClick(object? sender, RoutedEventArgs e)
    {
        _vm.AddKeyword();
        StatusText.Text = "已添加关键词，请编辑内容并选择匹配范围。";
        ShowToastMessage(StatusText.Text, FAInfoBarSeverity.Success);
    }

    private void OnRemoveKeywordClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: KeywordRule rule })
        {
            _vm.RemoveKeyword(rule);
            StatusText.Text = "已删除关键词。";
            ShowToastMessage(StatusText.Text, FAInfoBarSeverity.Success);
        }
    }

    private void ShowToastMessage(string message, FAInfoBarSeverity severity) =>
        this.ShowToast(new ToastMessage(message)
        {
            Severity = severity
        });
}