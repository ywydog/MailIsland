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

/// <summary>邮件页 ViewModel。</summary>
public partial class MailTabViewModel : ObservableObject
{
    private readonly MailIslandConfigHandler _config;
    private readonly IMailClientService _mail;
    private readonly MailCacheStore _cache;
    private readonly InlineImageCache _inlineImages;
    private readonly List<MailMessage> _allMails = new();
    private bool _loadImagesForCurrentMail;
    private bool _bodiesFilled;

    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _bodyCts;

    [ObservableProperty] private MailAccountSettings? _selectedAccount;
    [ObservableProperty] private MailMessage? _selectedMessage;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private Control? _bodyContent;
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private bool _loadBodyImages;
    [ObservableProperty] private string? _lastSavedFilePath;
    [ObservableProperty] private bool _hasSavedAttachment;
    [ObservableProperty] private bool _unreadOnly;
    [ObservableProperty] private bool _canLoadImagesOnce;

    public MailTabViewModel(
        MailIslandConfigHandler config,
        IMailClientService mail,
        MailCacheStore cache)
    {
        _config = config;
        _mail = mail;
        _cache = cache;
        _inlineImages = new InlineImageCache(config, mail);
        _loadBodyImages = config.Data.LoadBodyImages;

        Accounts = new ReadOnlyCollection<MailAccountSettings>(
            config.Data.Accounts.Where(a => a.Enabled).ToList());
        Messages = new ObservableCollection<MailMessage>();
        Attachments = new ObservableCollection<AttachmentItemViewModel>();

        if (Accounts.Count == 0)
        {
            Status = "还没有可用的邮箱账号，请先到“账号”页添加并填写授权码。";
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
        _allMails.Clear();
        _inlineImages.Clear();
        _bodyCts?.Cancel();
        _bodyCts?.Dispose();
        _bodyCts = null;
        _bodiesFilled = false;
        _loadImagesForCurrentMail = false;
        CanLoadImagesOnce = false;
        HasSavedAttachment = false;
        LastSavedFilePath = null;

        // 切换账号时取消上一个账号尚未完成的加载，避免结果串号
        _loadCts?.Cancel();

        if (value == null)
        {
            Status = "请选择一个收件账号。";
            return;
        }

        _config.SetSelectedAccount(value.Id);
        _ = LoadAsync();
    }

    /// <summary>按发件人、主题或正文过滤当前邮件列表。</summary>
    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnUnreadOnlyChanged(bool value) => ApplyFilter();

    /// <summary>切换正文图片加载开关并重建当前正文。</summary>
    partial void OnLoadBodyImagesChanged(bool value)
    {
        _config.Data.LoadBodyImages = value;
        _config.Save();

        _loadImagesForCurrentMail = false;
        CanLoadImagesOnce = !value && SelectedMessage?.HasHtml == true;

        if (SelectedMessage is { } mail)
        {
            RebuildBody(mail);
        }
    }

    /// <summary>仅为当前邮件加载一次图片，不改变全局设置。</summary>
    public void LoadImagesOnce()
    {
        if (SelectedMessage is not { } mail) return;

        _loadImagesForCurrentMail = true;
        CanLoadImagesOnce = false;
        RebuildBody(mail);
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
            body, fallback, LoadBodyImages || _loadImagesForCurrentMail, CreateInlineResolver(mail));
    }

    /// <summary>按需下载并缓存正文内嵌图片（cid: 引用），并发受限制且可随邮件切换取消。</summary>
    private async Task<byte[]?> LoadInlineImageAsync(MailMessage mail, string contentId)
    {
        var normalized = MimeContentId.Normalize(contentId);
        if (!mail.InlineParts.TryGetValue(normalized, out var partSpecifier)) return null;
        if (SelectedAccount is not { } acc) return null;

        var token = _bodyCts?.Token ?? CancellationToken.None;
        return await _inlineImages.GetAsync(acc, mail.Uid, partSpecifier, token).ConfigureAwait(false);
    }

    private InlineImageResolver? CreateInlineResolver(MailMessage mail) =>
        mail.InlineParts.Count == 0
            ? null
            : new InlineImageResolver(mail.InlineParts, cid => LoadInlineImageAsync(mail, cid));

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
            Status = "请选择一个收件账号。";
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

    /// <summary>下载附件到桌面（重名自动追加序号），过程中更新条目内的进度。</summary>
    public async Task DownloadAttachmentAsync(AttachmentItemViewModel attachment, CancellationToken ct = default)
    {
        if (attachment.IsDownloading) return;

        if (SelectedAccount is not { } acc || SelectedMessage is not { } mail)
        {
            Status = "请先选择邮件。";
            return;
        }
        if (string.IsNullOrWhiteSpace(acc.EncryptedPassword))
        {
            Status = "该账号尚未设置授权码。";
            return;
        }

        attachment.BeginDownload();
        var progress = new Progress<double>(attachment.ReportProgress);

        try
        {
            Status = $"正在下载 {attachment.FileName}…";
            var plainPassword = _config.Protector.Decrypt(acc.EncryptedPassword);
            var bytes = await _mail.DownloadAttachmentAsync(
                acc, plainPassword, mail.Uid, attachment.Model.PartSpecifier, ct, progress);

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

    /// <summary>拉取所选账号的最近邮件。</summary>
    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (SelectedAccount is not { } acc) return;
        if (string.IsNullOrWhiteSpace(acc.EncryptedPassword))
        {
            Status = "该账号尚未设置授权码。";
            return;
        }

        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loadCts = cts;

        var accountId = acc.Id;
        IsLoading = true;
        _bodiesFilled = false;
        Status = "正在加载邮件…";
        try
        {
            var plainPassword = _config.Protector.Decrypt(acc.EncryptedPassword);
            var list = await _mail.FetchRecentAsync(
                acc, plainPassword, _config.Data.MailCountLimit, includeBodies: false, cts.Token);

            // 请求期间账号已切换则丢弃结果
            if (cts.IsCancellationRequested || SelectedAccount?.Id != accountId) return;

            SetMails(list);
            UpdateLoadStatus(list.Count);
            await _cache.SaveAsync(accountId, list, cts.Token);

            // 先展示列表，再在后台补正文，避免打开页面时顺序下载全部正文
            _ = LoadBodiesAsync(acc, plainPassword, list, accountId, cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested || SelectedAccount?.Id != accountId) return;

            // 网络/服务器不可用时回退到上次成功拉取的本地缓存
            var cached = await _cache.TryLoadAsync(accountId, cts.Token);
            if (cached is { Count: > 0 })
            {
                _bodiesFilled = true;
                SetMails(cached);
                if (string.IsNullOrWhiteSpace(SearchText))
                {
                    Status = $"无法连接服务器，显示本地缓存（{cached.Count} 封）：{ex.Message}";
                }
            }
            else
            {
                Status = ex.Message;
            }
        }
        finally
        {
            if (ReferenceEquals(_loadCts, cts)) IsLoading = false;
        }
    }

    private void SetMails(IReadOnlyList<MailMessage> mails)
    {
        _allMails.Clear();
        _allMails.AddRange(mails);
        ApplyFilter();
    }

    /// <summary>后台补齐列表正文，完成后刷新选中邮件并按正文重新筛选。</summary>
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

            // 正文补齐后让正文搜索生效；详情打开时先不重建列表，避免打断阅读
            if (!string.IsNullOrWhiteSpace(SearchText) && SelectedMessage is null)
            {
                ApplyFilter();
            }

            await _cache.SaveAsync(accountId, list, ct);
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

    /// <summary>重新应用当前筛选（例如返回列表时同步已读状态）。</summary>
    public void RefreshFilter() => ApplyFilter();

    private void ApplyFilter()
    {
        var query = SearchText?.Trim() ?? "";
        IEnumerable<MailMessage> source = _allMails;
        if (UnreadOnly)
        {
            source = source.Where(mail => mail.IsUnread);
        }

        var items = query.Length == 0
            ? source.ToList()
            : source.Where(mail => Matches(mail, query)).ToList();

        Messages.Clear();
        foreach (var message in items) Messages.Add(message);

        if (query.Length > 0)
        {
            Status = items.Count == 0
                ? $"没有匹配“{query}”的邮件。"
                : $"找到 {items.Count} 封匹配邮件（共 {_allMails.Count} 封）。";
        }
    }

    private void UpdateLoadStatus(int total)
    {
        if (!string.IsNullOrWhiteSpace(SearchText)) return;

        Status = total == 0 ? "该账号暂无邮件。" : $"共 {total} 封邮件";
    }

    private static bool Matches(MailMessage mail, string query) =>
        Contains(mail.Subject, query) ||
        Contains(mail.SenderName, query) ||
        Contains(mail.SenderEmail, query) ||
        Contains(mail.TextBody, query);

    private static bool Contains(string? text, string query) =>
        !string.IsNullOrEmpty(text) && text.Contains(query, StringComparison.OrdinalIgnoreCase);

    partial void OnSelectedMessageChanged(MailMessage? value)
    {
        BodyContent = null;
        Attachments.Clear();
        _bodyCts?.Cancel();
        _bodyCts?.Dispose();
        _bodyCts = null;
        _loadImagesForCurrentMail = false;
        CanLoadImagesOnce = false;
        if (value == null) return;

        foreach (var attachment in value.Attachments)
        {
            Attachments.Add(new AttachmentItemViewModel(attachment));
        }

        // 打开邮件即视为已读：本地立即更新，同时同步到服务器
        if (value.IsUnread)
        {
            value.IsUnread = false;
            _ = MarkAsReadAsync(value);
        }

        CanLoadImagesOnce = !LoadBodyImages && value.HasHtml;
        RebuildBody(value);
    }

    private async Task MarkAsReadAsync(MailMessage mail)
    {
        if (SelectedAccount is not { } acc) return;
        if (string.IsNullOrWhiteSpace(acc.EncryptedPassword)) return;

        try
        {
            var plainPassword = _config.Protector.Decrypt(acc.EncryptedPassword);
            await _mail.MarkAsReadAsync(acc, plainPassword, mail.Uid, CancellationToken.None);
        }
        catch
        {
            // 同步失败不打扰用户，下次刷新仍按服务器状态显示
        }
    }
}
