using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;
using MailIsland.Models;
using MailIsland.Services;
using MailIsland.Storage;

namespace MailIsland.SettingsPage.SettingsViewModels;

/// <summary>发件箱页 ViewModel。</summary>
public partial class SentTabViewModel : ObservableObject
{
    private readonly MailIslandConfigHandler _config;
    private readonly IMailClientService _mail;
    private readonly InlineImageCache _inlineImages;

    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _bodyCts;
    private bool _bodiesFilled;

    [ObservableProperty] private MailAccountSettings? _selectedAccount;
    [ObservableProperty] private MailMessage? _selectedMessage;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private Control? _bodyContent;
    [ObservableProperty] private string? _lastSavedFilePath;
    [ObservableProperty] private bool _hasSavedAttachment;

    public SentTabViewModel(MailIslandConfigHandler config, IMailClientService mail)
    {
        _config = config;
        _mail = mail;
        _inlineImages = new InlineImageCache(config, mail);

        Accounts = new ReadOnlyCollection<MailAccountSettings>(
            config.Data.Accounts.Where(a => a.Enabled).ToList());
        Messages = new ObservableCollection<MailMessage>();
        Attachments = new ObservableCollection<AttachmentItemViewModel>();

        if (Accounts.Count == 0)
        {
            Status = "还没有可用的邮箱账号，请先到“账号”页添加。";
        }
    }

    public IReadOnlyList<MailAccountSettings> Accounts { get; }
    public ObservableCollection<MailMessage> Messages { get; }
    public ObservableCollection<AttachmentItemViewModel> Attachments { get; }

    partial void OnSelectedAccountChanged(MailAccountSettings? value)
    {
        SelectedMessage = null;
        BodyContent = null;
        Attachments.Clear();
        Messages.Clear();
        _inlineImages.Clear();
        _bodyCts?.Cancel();
        _bodyCts?.Dispose();
        _bodyCts = null;
        _bodiesFilled = false;
        HasSavedAttachment = false;
        LastSavedFilePath = null;

        _loadCts?.Cancel();

        if (value == null)
        {
            Status = "请选择一个账号。";
            return;
        }

        _config.SetSelectedAccount(value.Id);
        _ = LoadAsync();
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (SelectedAccount is not { } account) return;
        if (string.IsNullOrWhiteSpace(account.EncryptedPassword))
        {
            Status = "该账号尚未设置授权码。";
            return;
        }

        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loadCts = cts;

        var accountId = account.Id;
        IsLoading = true;
        _bodiesFilled = false;
        Status = "正在加载已发送邮件…";
        try
        {
            var plainPassword = _config.Protector.Decrypt(account.EncryptedPassword);
            var list = await _mail.FetchSentAsync(
                account, plainPassword, _config.Data.MailCountLimit, cts.Token, includeBodies: false);

            if (cts.IsCancellationRequested || SelectedAccount?.Id != accountId) return;

            Messages.Clear();
            foreach (var message in list) Messages.Add(message);
            Status = list.Count == 0 ? "已发送文件夹为空。" : $"共 {list.Count} 封已发送邮件";

            _ = LoadBodiesAsync(account, plainPassword, list, accountId, cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested || SelectedAccount?.Id != accountId) return;
            Status = ex.Message;
        }
        finally
        {
            if (ReferenceEquals(_loadCts, cts)) IsLoading = false;
        }
    }

    partial void OnSelectedMessageChanged(MailMessage? value)
    {
        BodyContent = null;
        Attachments.Clear();
        _bodyCts?.Cancel();
        _bodyCts?.Dispose();
        _bodyCts = null;
        HasSavedAttachment = false;
        LastSavedFilePath = null;
        if (value == null) return;

        foreach (var attachment in value.Attachments)
        {
            Attachments.Add(new AttachmentItemViewModel(attachment));
        }

        RebuildBody(value);
    }

    private void RebuildBody(MailMessage mail)
    {
        _bodyCts?.Cancel();
        _bodyCts?.Dispose();
        _bodyCts = new CancellationTokenSource();

        var body = mail.HasHtml ? mail.HtmlBody : null;
        var fallback = mail.TextBody;
        if (string.IsNullOrWhiteSpace(fallback) && !_bodiesFilled)
        {
            fallback = "正文加载中…";
        }

        BodyContent = HtmlToAvaloniaRenderer.Build(
            body, fallback, _config.Data.LoadBodyImages, CreateInlineResolver(mail));
    }

    /// <summary>后台补齐正文，完成后刷新当前选中邮件。</summary>
    private async Task LoadBodiesAsync(
        MailAccountSettings account, string plainPassword, List<MailMessage> list,
        string accountId, CancellationToken ct)
    {
        if (list.Count == 0) return;

        try
        {
            await _mail.FillBodiesAsync(account, plainPassword, list, ct);
            if (ct.IsCancellationRequested || SelectedAccount?.Id != accountId) return;

            _bodiesFilled = true;
            if (SelectedMessage is { } selected && list.Any(mail => mail.Uid == selected.Uid))
            {
                RebuildBody(selected);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (SelectedAccount?.Id == accountId)
            {
                Status = $"正文加载失败：{ex.Message}";
            }
        }
    }

    /// <summary>生成一份保留完整排版的 HTML 文件，供系统浏览器打开。</summary>
    public async Task<string?> BuildBrowserPreviewAsync(CancellationToken ct = default)
    {
        if (SelectedMessage is not { } mail)
        {
            Status = "请先选择邮件。";
            return null;
        }

        if (SelectedAccount is not { } account)
        {
            Status = "请选择一个账号。";
            return null;
        }

        var html = await MailHtmlBrowserPreview.BuildAsync(
            mail.HtmlBody,
            mail.TextBody,
            mail.InlineParts,
            contentId => LoadPreviewInlineImageAsync(account, mail, contentId, ct),
            ct);
        return await MailHtmlBrowserPreview.WriteTempFileAsync(html, ct);
    }

    private async Task<byte[]?> LoadPreviewInlineImageAsync(
        MailAccountSettings account, MailMessage mail, string contentId, CancellationToken ct)
    {
        var normalized = MimeContentId.Normalize(contentId);
        return mail.InlineParts.TryGetValue(normalized, out var partSpecifier)
            ? await _inlineImages.GetAsync(account, mail.Uid, partSpecifier, ct)
            : null;
    }

    /// <summary>下载附件到桌面，过程中更新条目内的进度。</summary>
    public async Task DownloadAttachmentAsync(AttachmentItemViewModel attachment, CancellationToken ct = default)
    {
        if (attachment.IsDownloading) return;

        if (SelectedAccount is not { } account || SelectedMessage is not { } mail)
        {
            Status = "请先选择邮件。";
            return;
        }
        if (string.IsNullOrWhiteSpace(account.EncryptedPassword))
        {
            Status = "该账号尚未设置授权码。";
            return;
        }

        attachment.BeginDownload();
        var progress = new Progress<double>(attachment.ReportProgress);

        try
        {
            Status = $"正在下载 {attachment.FileName}…";
            var plainPassword = _config.Protector.Decrypt(account.EncryptedPassword);
            var bytes = await _mail.DownloadAttachmentAsync(
                account, plainPassword, mail.Uid, attachment.Model.PartSpecifier, ct, progress);

            var directory = AttachmentStorage.GetDownloadDirectory();
            var path = AttachmentStorage.BuildTargetPath(directory, attachment.FileName);
            await File.WriteAllBytesAsync(path, bytes, ct);

            attachment.CompleteDownload(path);
            if (SelectedMessage != mail) return;

            LastSavedFilePath = path;
            HasSavedAttachment = true;
            Status = $"已保存到桌面：{Path.GetFileName(path)}";
        }
        catch (OperationCanceledException)
        {
            attachment.FailDownload();
        }
        catch (Exception ex)
        {
            attachment.FailDownload();
            Status = $"下载失败：{ex.Message}";
        }
    }

    /// <summary>在资源管理器中定位最近保存的附件。</summary>
    public void OpenContainingFolder()
    {
        if (string.IsNullOrWhiteSpace(LastSavedFilePath)) return;

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{LastSavedFilePath}\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            Status = $"无法打开文件夹：{ex.Message}";
        }
    }

    private async Task<byte[]?> LoadInlineImageAsync(MailMessage mail, string contentId)
    {
        var normalized = MimeContentId.Normalize(contentId);
        if (!mail.InlineParts.TryGetValue(normalized, out var partSpecifier)) return null;
        if (SelectedAccount is not { } account) return null;

        var token = _bodyCts?.Token ?? CancellationToken.None;
        return await _inlineImages.GetAsync(account, mail.Uid, partSpecifier, token).ConfigureAwait(false);
    }

    private InlineImageResolver? CreateInlineResolver(MailMessage mail) =>
        mail.InlineParts.Count == 0
            ? null
            : new InlineImageResolver(mail.InlineParts, cid => LoadInlineImageAsync(mail, cid));
}
