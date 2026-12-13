using Avalonia.Controls;
using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Models.UI;
using ClassIsland.Shared;
using FluentAvalonia.UI.Controls;
using MailIsland.ConfigHandlers;
using MailIsland.Services;
using MailIsland.SettingsPage.SettingsViewModels;
using MailIsland.Shared;

namespace MailIsland.SettingsPage.Views;

/// <summary>“消息窗口”独立设置页，与“消息提醒”“发件箱”同级，仅在启用消息窗口后由插件注册。</summary>
[Group(GlobalConstants.SettingsGroupId)]
[SettingsPageInfo(GlobalConstants.MessageWindowSettingsPageId, "消息窗口", FluentIcons.MailAlertRegular,
    FluentIcons.MailAlertRegular, true)]
public partial class MessageWindowSettingsPage : SettingsPageBase
{
    private readonly MailIslandConfigHandler _config;
    private readonly MessageWindowSettingsViewModel _viewModel;

    public MessageWindowSettingsPage()
    {
        InitializeComponent();

        _config = IAppHost.GetService<MailIslandConfigHandler>();
        _viewModel = new MessageWindowSettingsViewModel(_config);
        DataContext = _viewModel;

        TypeRuleList.ItemsSource = _viewModel.TypeRules;
        AddTypeRuleButton.Click += OnAddTypeRuleClick;
        _viewModel.NotificationChannelChanged += (_, message) =>
            ShowToastMessage(message, FAInfoBarSeverity.Success);
    }

    private void OnAddTypeRuleClick(object? sender, RoutedEventArgs e)
    {
        _viewModel.AddTypeRule();
        ShowToastMessage(_viewModel.Status, FAInfoBarSeverity.Success);
    }

    private void OnRemoveTypeRuleClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MessageTypeRuleViewModel rule })
        {
            _viewModel.RemoveTypeRule(rule);
            ShowToastMessage(_viewModel.Status, FAInfoBarSeverity.Success);
        }
    }

    private void OnResetWindowSizeClick(object? sender, RoutedEventArgs e)
    {
        _viewModel.ResetWindowSize();
        ShowToastMessage(_viewModel.Status, FAInfoBarSeverity.Success);
    }

    private void OnPreviewClick(object? sender, RoutedEventArgs e)
    {
        _viewModel.Save();
        var service = IAppHost.TryGetService<MessageWindowService>();
        if (service is null)
        {
            _viewModel.Status = "消息窗口服务尚未加载，请重启 ClassIsland 后再试。";
            ShowToastMessage(_viewModel.Status, FAInfoBarSeverity.Error);
            return;
        }

        service.ShowPreview(_config.Data.MessageWindow.Clone());
        _viewModel.Status = "已打开预览窗口。";
        ShowToastMessage(_viewModel.Status, FAInfoBarSeverity.Success);
    }

    private void ShowToastMessage(string message, FAInfoBarSeverity severity) =>
        this.ShowToast(new ToastMessage(message)
        {
            Severity = severity
        });
}
