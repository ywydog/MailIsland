using System;
using System.Diagnostics;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Models.UI;
using ClassIsland.Shared;
using FluentAvalonia.UI.Controls;
using MailIsland.ConfigHandlers;
using MailIsland.Models;
using MailIsland.Services;
using MailIsland.Shared;
using MailIsland.SettingsPage.SettingsViewModels;

namespace MailIsland.SettingsPage.Views;

/// <summary>发件箱设置页：浏览已发送邮件并写新邮件。</summary>
[Group(GlobalConstants.SettingsGroupId)]
[SettingsPageInfo("mailisland.settings.sent", "发件箱", FluentIcons.SendRegular, FluentIcons.SendRegular)]
public partial class SentTabPage : SettingsPageBase
{
    private readonly SentTabViewModel _vm;

    public SentTabPage()
    {
        InitializeComponent();

        _vm = new SentTabViewModel(
            IAppHost.GetService<MailIslandConfigHandler>(),
            IAppHost.GetService<IMailClientService>());
        DataContext = _vm;

        AccountCombo.ItemsSource = _vm.Accounts;
        AccountCombo.SelectionChanged += OnAccountComboChanged;
        MessageList.SelectionChanged += OnMessageSelectionChanged;

        ComposeView.Closed += OnComposeClosed;

        if ((_vm.Accounts.FirstOrDefault(a => a.IsSelected) ?? _vm.Accounts.FirstOrDefault()) is { } first)
        {
            AccountCombo.SelectedItem = first;
            _vm.SelectedAccount = first;
        }
    }

    private void OnAccountComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (AccountCombo.SelectedItem is Logic.Config.MailAccountSettings account)
        {
            _vm.SelectedAccount = account;
        }
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        await _vm.LoadAsync();
        ShowStatusToast();
    }

    private void OnMessageSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (MessageList.SelectedItem is not MailMessage mail)
        {
            ShowList();
            return;
        }

        _vm.SelectedMessage = mail;

        DetailSubject.Text = mail.SubjectDisplay;
        DetailTo.Text = $"收件人：{mail.RecipientsDisplay}";
        DetailDate.Text = mail.Date == default
            ? "时间：未知"
            : $"时间：{mail.Date.ToLocalTime():yyyy-MM-dd HH:mm}";

        AttachmentHeader.IsVisible = _vm.Attachments.Count > 0;

        HeaderBar.IsVisible = false;
        ListView.IsVisible = false;
        DetailView.IsVisible = true;
    }

    private void OnBackClick(object? sender, RoutedEventArgs e)
    {
        MessageList.SelectedItem = null;
        ShowList();
    }

    private void OnComposeClick(object? sender, RoutedEventArgs e)
    {
        if (_vm.SelectedAccount is not { } account)
        {
            _vm.Status = "请先到“账号”页添加邮箱账号。";
            ShowStatusToast();
            return;
        }

        HeaderBar.IsVisible = false;
        ListView.IsVisible = false;
        DetailView.IsVisible = false;

        ComposeView.Begin(account);
    }

    private void OnComposeClosed(object? sender, EventArgs e)
    {
        ShowList();
        _ = _vm.LoadAsync();
    }

    private async void OnDownloadAttachmentClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AttachmentItemViewModel attachment })
        {
            await _vm.DownloadAttachmentAsync(attachment);
            ShowStatusToast();
        }
    }

    private void OnOpenFolderClick(object? sender, RoutedEventArgs e)
    {
        _vm.OpenContainingFolder();
        if (_vm.Status.StartsWith("无法打开文件夹", StringComparison.Ordinal))
        {
            ShowStatusToast();
        }
    }

    private async void OnCopyBodyClick(object? sender, RoutedEventArgs e)
    {
        var text = _vm.SelectedMessage?.TextBody;
        if (string.IsNullOrWhiteSpace(text))
        {
            this.ShowToast(new ToastMessage("当前邮件没有可复制的正文。")
            {
                Severity = FAInfoBarSeverity.Warning
            });
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            this.ShowToast(new ToastMessage("无法访问剪贴板。")
            {
                Severity = FAInfoBarSeverity.Error
            });
            return;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            this.ShowToast(new ToastMessage("已复制邮件正文。")
            {
                Severity = FAInfoBarSeverity.Success
            });
        }
        catch (Exception ex)
        {
            this.ShowToast(new ToastMessage($"复制失败：{ex.Message}")
            {
                Severity = FAInfoBarSeverity.Error
            });
        }
    }

    private async void OnOpenInBrowserClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var path = await _vm.BuildBrowserPreviewAsync();
            if (string.IsNullOrWhiteSpace(path))
            {
                ShowStatusToast();
                return;
            }

            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            this.ShowToast(new ToastMessage("已在浏览器中打开邮件。")
            {
                Severity = FAInfoBarSeverity.Success
            });
        }
        catch (Exception ex)
        {
            this.ShowToast(new ToastMessage($"打开浏览器失败：{ex.Message}")
            {
                Severity = FAInfoBarSeverity.Error
            });
        }
    }

    private void ShowStatusToast()
    {
        var status = _vm.Status;
        if (string.IsNullOrWhiteSpace(status))
        {
            return;
        }

        var severity = status.StartsWith("共 ", StringComparison.Ordinal) ||
                       status == "已发送文件夹为空。" ||
                       status.StartsWith("已保存到桌面", StringComparison.Ordinal)
            ? FAInfoBarSeverity.Success
            : FAInfoBarSeverity.Error;

        this.ShowToast(new ToastMessage(status)
        {
            Severity = severity
        });
    }

    private void ShowList()
    {
        _vm.SelectedMessage = null;

        DetailSubject.Text = "";
        DetailTo.Text = "";
        DetailDate.Text = "";
        AttachmentHeader.IsVisible = false;

        DetailView.IsVisible = false;
        HeaderBar.IsVisible = true;
        ListView.IsVisible = true;
    }
}
