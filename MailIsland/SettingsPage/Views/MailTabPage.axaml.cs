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
using MailIsland.Storage;

namespace MailIsland.SettingsPage.Views;

/// <summary>邮件设置页。</summary>
[Group(GlobalConstants.SettingsGroupId)]
[SettingsPageInfo("mailisland.settings.mail", "收件箱", FluentIcons.MailInboxRegular, FluentIcons.MailInboxRegular)]
public partial class MailTabPage : SettingsPageBase
{
    private readonly MailTabViewModel _vm;

    public MailTabPage()
    {
        InitializeComponent();

        _vm = new MailTabViewModel(
            IAppHost.GetService<MailIslandConfigHandler>(),
            IAppHost.GetService<IMailClientService>(),
            IAppHost.GetService<MailCacheStore>());
        DataContext = _vm;

        AccountCombo.ItemsSource = _vm.Accounts;
        AccountCombo.SelectionChanged += OnAccountComboChanged;
        RefreshButton.Click += OnRefreshClick;
        MessageList.SelectionChanged += OnMessageSelectionChanged;
        ComposeView.Closed += (_, _) =>
        {
            MessageList.SelectedItem = null;
            ShowList();
        };

        if ((_vm.Accounts.FirstOrDefault(a => a.IsSelected) ?? _vm.Accounts.FirstOrDefault()) is { } first)
        {
            AccountCombo.SelectedItem = first;
            _vm.SelectedAccount = first;
        }
    }

    private void OnAccountComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (AccountCombo.SelectedItem is Logic.Config.MailAccountSettings acc)
        {
            _vm.SelectedAccount = acc;
        }
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        await _vm.LoadAsync();
        ShowStatusToast();
    }

    private void OnMessageSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (MessageList.SelectedItem is not MailMessage msg)
        {
            ShowList();
            return;
        }

        _vm.SelectedMessage = msg;

        DetailSubject.Text = msg.SubjectDisplay;

        var senderName = msg.SenderName.Trim().Trim('"').Trim();
        var from = string.IsNullOrWhiteSpace(msg.SenderEmail)
            ? msg.SenderDisplay
            : string.IsNullOrWhiteSpace(senderName)
                ? msg.SenderEmail
                : $"{senderName} <{msg.SenderEmail}>";
        DetailFrom.Text = $"发件人：{from}";
        DetailDate.Text = msg.Date == default
            ? "时间：未知"
            : $"时间：{msg.Date.ToLocalTime():yyyy-MM-dd HH:mm}";

        AttachmentHeader.IsVisible = _vm.Attachments.Count > 0;

        DetailContent.IsVisible = true;
        DetailHint.IsVisible = false;

        ShowDetailPage();
    }

    /// <summary>切换到整页详情。</summary>
    private void ShowDetailPage()
    {
        ListView.IsVisible = false;
        HeaderBar.IsVisible = false;
        DetailView.IsVisible = true;
    }

    /// <summary>返回整页列表，并清空详情内容。</summary>
    private void ShowList()
    {
        _vm.SelectedMessage = null;

        DetailSubject.Text = "";
        DetailFrom.Text = "";
        DetailDate.Text = "";
        AttachmentHeader.IsVisible = false;
        DetailContent.IsVisible = false;
        DetailHint.IsVisible = true;

        DetailView.IsVisible = false;
        ListView.IsVisible = true;
        HeaderBar.IsVisible = true;
    }

    private void OnBackClick(object? sender, RoutedEventArgs e)
    {
        // 清空选择，保证再次点击同一封邮件仍能打开详情
        MessageList.SelectedItem = null;
        ShowList();

        // “仅看未读”下，已读邮件在返回列表后立即移除
        _vm.RefreshFilter();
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

    private void OnLoadImagesOnceClick(object? sender, RoutedEventArgs e) => _vm.LoadImagesOnce();

    // ---------- 写邮件 / 回复 / 转发（复用发件箱页的写邮件控件） ----------

    private void OnComposeClick(object? sender, RoutedEventArgs e) => OpenCompose(null, null, null);

    private void OnReplyClick(object? sender, RoutedEventArgs e)
    {
        if (_vm.SelectedMessage is not { } mail) return;

        var quote = _vm.SelectedAccount?.QuoteOriginal == true ? BuildQuote(mail) : null;
        OpenCompose(mail.SenderEmail, PrefixSubject(mail.Subject, "Re:"), quote);
    }

    private void OnForwardClick(object? sender, RoutedEventArgs e)
    {
        if (_vm.SelectedMessage is not { } mail) return;

        OpenCompose(null, PrefixSubject(mail.Subject, "Fwd:"), BuildQuote(mail));
    }

    private void OpenCompose(string? to, string? subject, string? quote)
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
        ComposeView.Begin(account, to, subject, quote);
    }

    private void ShowStatusToast()
    {
        var status = _vm.Status;
        if (string.IsNullOrWhiteSpace(status))
        {
            return;
        }

        var severity = status.StartsWith("共 ", StringComparison.Ordinal) ||
                       status == "该账号暂无邮件。" ||
                       status.StartsWith("已保存到桌面", StringComparison.Ordinal)
            ? FAInfoBarSeverity.Success
            : status.StartsWith("无法连接服务器", StringComparison.Ordinal)
                ? FAInfoBarSeverity.Warning
                : FAInfoBarSeverity.Error;

        this.ShowToast(new ToastMessage(status)
        {
            Severity = severity
        });
    }

    private static string PrefixSubject(string subject, string prefix)
    {
        var text = string.IsNullOrWhiteSpace(subject) ? "(无主题)" : subject.Trim();
        return text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? text
            : $"{prefix} {text}";
    }

    private static string BuildQuote(MailMessage mail)
    {
        var senderName = mail.SenderName.Trim().Trim('"').Trim();
        var sender = string.IsNullOrWhiteSpace(mail.SenderEmail)
            ? senderName
            : string.IsNullOrWhiteSpace(senderName)
                ? mail.SenderEmail
                : $"{senderName} <{mail.SenderEmail}>";
        var date = mail.Date == default
            ? "未知"
            : mail.Date.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

        return $"\n\n---------- 原邮件 ----------\n发件人：{sender}\n时间：{date}\n\n{mail.TextBody}";
    }
}