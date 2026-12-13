using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared.Enums;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;
using MailIsland.Logic.Contacts;
using MailIsland.Logic.Keyword;
using MailIsland.Logic.Mail;
using MailIsland.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MailIsland.Services;

/// <summary>
/// 后台轮询服务：按配置间隔拉取各启用账号的新邮件，
/// 命中关键词（或无关键词规则时）推送提醒，并触发同步状态事件。
/// </summary>
public sealed class MailPollingService : BackgroundService
{
    private readonly MailIslandConfigHandler _config;
    private readonly IMailClientService _mail;
    private readonly MailNotificationProvider _notifier;
    private readonly ILessonsService _lessons;
    private readonly ILogger<MailPollingService> _logger;

    private readonly Dictionary<string, uint> _lastUidByAccount = new();
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    public MailPollingService(
        MailIslandConfigHandler config,
        IMailClientService mail,
        MailNotificationProvider notifier,
        ILessonsService lessons,
        ILogger<MailPollingService> logger)
    {
        _config = config;
        _mail = mail;
        _notifier = notifier;
        _lessons = lessons;
        _logger = logger;
    }

    /// <summary>同步状态变化：arg = 描述文本。状态供 UI 展示，统一切到 UI 线程通知。</summary>
    public event EventHandler<string>? SyncStatusChanged;

    /// <summary>新邮件到达（供自动化触发器订阅）。</summary>
    public event EventHandler<MailMessage>? NewMailReceived;

    /// <summary>上次同步时间。</summary>
    public DateTimeOffset? LastSyncTime { get; private set; }

    /// <summary>是否正在同步。</summary>
    public bool IsSyncing { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 启动后立即同步一次，随后按配置间隔循环
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SyncOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "邮件同步过程发生未处理异常");
            }

            var intervalMinutes = Math.Max(1, _config.Data.PollIntervalMinutes);
            await Task.Delay(TimeSpan.FromMinutes(intervalMinutes), stoppingToken);
        }
    }

    /// <summary>手动触发一次同步（供 UI 刷新调用）。</summary>
    public async Task SyncOnceAsync(CancellationToken ct = default)
    {
        if (!await _syncLock.WaitAsync(TimeSpan.Zero, ct))
        {
            RaiseSyncStatus("同步进行中…");
            return;
        }

        try
        {
            IsSyncing = true;
            var accounts = _config.Data.Accounts.Where(a => a.Enabled &&
                !string.IsNullOrWhiteSpace(a.Email) && !string.IsNullOrWhiteSpace(a.ImapServer)).ToList();

            RaiseSyncStatus(accounts.Count == 0 ? "无启用账号" : $"正在同步 {accounts.Count} 个账号…");
            _logger.LogDebug("开始同步：{Count} 个账号", accounts.Count);

            var started = DateTimeOffset.Now;
            var totalNew = 0;
            foreach (var account in accounts)
            {
                totalNew += await SyncAccountAsync(account, ct);
            }

            var elapsed = (DateTimeOffset.Now - started).TotalMilliseconds;
            if (totalNew > 0)
            {
                _logger.LogInformation("同步完成：{Accounts} 个账号，新增 {NewMails} 封，用时 {Elapsed} ms",
                    accounts.Count, totalNew, (long)elapsed);
            }
            else
            {
                _logger.LogDebug("同步完成：{Accounts} 个账号，无新邮件，用时 {Elapsed} ms",
                    accounts.Count, (long)elapsed);
            }

            // 清理已删除账号的水位，避免字典无限增长
            var activeIds = _config.Data.Accounts.Select(a => a.Id).ToHashSet();
            foreach (var staleId in _lastUidByAccount.Keys.Where(id => !activeIds.Contains(id)).ToList())
            {
                _lastUidByAccount.Remove(staleId);
            }

            LastSyncTime = DateTimeOffset.Now;
            RaiseSyncStatus($"同步完成（{DateTime.Now:HH:mm:ss}）");
        }
        finally
        {
            IsSyncing = false;
            _syncLock.Release();
        }
    }

    private async Task<int> SyncAccountAsync(MailAccountSettings account, CancellationToken ct)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(account.EncryptedPassword))
            {
                _logger.LogDebug("账号 {Account} 未设置授权码，跳过", MaskEmail(account.Email));
                return 0;
            }

            string plainPassword;
            try
            {
                plainPassword = _config.Protector.Decrypt(account.EncryptedPassword);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "账号 {Account} 授权码解密失败，跳过", MaskEmail(account.Email));
                RaiseSyncStatus($"账号 {account.DisplayName} 授权码解密失败，请重新填写");
                return 0;
            }

            // 轮询只取摘要，再为真正的新邮件补正文，避免每轮下载全部正文
            var mails = await _mail.FetchRecentAsync(
                account, plainPassword, _config.Data.MailCountLimit, includeBodies: false, ct);

            var prefix = account.Id;

            // 首轮同步只建立水位，不推送任何提醒；否则除最旧一封外的全部邮件都会被当作新邮件推送
            var isFirstSync = !_lastUidByAccount.TryGetValue(prefix, out var lastUid);
            var watermark = isFirstSync ? 0u : lastUid;

            var newMails = new List<MailMessage>();
            foreach (var mail in mails.OrderBy(m => m.Uid))
            {
                if (!isFirstSync && mail.Uid > watermark) newMails.Add(mail);
                if (mail.Uid > watermark) watermark = mail.Uid;
            }

            if (newMails.Count > 0)
            {
                _logger.LogInformation("账号 {Account} 新增 {Count} 封邮件",
                    MaskEmail(account.Email), newMails.Count);

                // 仅拉取新邮件正文；失败则不推进水位，下一轮重试
                await _mail.FillBodiesAsync(account, plainPassword, newMails, ct);

                // 自动化按每封新邮件触发，不受提醒开关与免打扰影响
                foreach (var mail in newMails)
                {
                    var capturedMail = mail;
                    RunOnUiThread(() =>
                    {
                        try
                        {
                            NewMailReceived?.Invoke(this, capturedMail);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "触发新邮件自动化失败");
                        }
                    });
                }

                var capturedAccount = account;
                var capturedMails = newMails.ToList();
                RunOnUiThread(() => NotifyNewMails(capturedAccount, capturedMails));
            }

            _lastUidByAccount[prefix] = watermark;
            return newMails.Count;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "账号 {Account} 同步失败", MaskEmail(account.Email));
            RaiseSyncStatus($"账号 {account.DisplayName} 同步失败");
            return 0;
        }
    }

    /// <summary>
    /// 把一封本地模拟邮件送入收信链路：触发新邮件自动化，并按当前提醒设置推送提醒。
    /// 不访问邮箱服务器，可在离线环境使用。
    /// </summary>
    public void SimulateIncomingMail(MailMessage mail, MailAccountSettings? account)
    {
        RunOnUiThread(() =>
        {
            try
            {
                NewMailReceived?.Invoke(this, mail);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "触发本地模拟新邮件自动化失败");
            }

            if (account is null)
            {
                return;
            }

            try
            {
                NotifyNewMails(account, new[] { mail });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "推送本地模拟新邮件提醒失败");
            }
        });
    }

    /// <summary>按提醒规则推送新邮件；受全局开关、账号开关与免打扰时段约束。</summary>
    private void NotifyNewMails(MailAccountSettings account, IReadOnlyList<MailMessage> mails)
    {
        if (!_config.Data.NotifyEnabled || !account.NotifyEnabled)
        {
            _logger.LogDebug("跳过新邮件提醒：全局或账号提醒已关闭");
            return;
        }

        if (_config.Data.QuietHoursEnabled)
        {
            if (QuietHours.IsQuietTime(DateTime.Now, _config.Data.QuietHoursPeriods))
            {
                _logger.LogDebug("跳过新邮件提醒：当前处于免打扰时段");
                return;
            }

            if (_config.Data.QuietDuringClass && _lessons.CurrentState == TimeState.OnClass)
            {
                _logger.LogDebug("跳过新邮件提醒：当前正在上课");
                return;
            }
        }

        var groupFilterActive = _config.Data.SettingsPages.ContactGroupsPage &&
                                _config.Data.NotifyGroupFilterEnabled &&
                                _config.Data.NotifyContactGroupIds.Count > 0;
        var notifyGroupEmails = groupFilterActive
            ? BuildNotifyGroupEmailSet()
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var matched = new List<(MailMessage Mail, string? Keyword)>();
        foreach (var mail in mails)
        {
            if (groupFilterActive &&
                !notifyGroupEmails.Contains((mail.SenderEmail ?? "").Trim()))
            {
                continue;
            }

            var (hit, keyword) = MatchKeyword(mail);
            if (hit) matched.Add((mail, keyword));
        }

        if (matched.Count == 0)
        {
            _logger.LogDebug("跳过新邮件提醒：未命中通讯组或关键词条件");
            return;
        }

        // 多封新邮件可合并为一条，避免连续弹出刷屏
        if (_config.Data.NotifySummaryMode && matched.Count > 1)
        {
            _logger.LogInformation("推送合并提醒：{Count} 封新邮件", matched.Count);
            _notifier.NotifySummary(account, matched.Select(item => item.Mail).ToList(), _config.Data);
            return;
        }

        _logger.LogInformation("推送新邮件提醒：{Count} 封", matched.Count);
        foreach (var (mail, keyword) in matched)
        {
            _notifier.Notify(mail, account, _config.Data, !string.IsNullOrEmpty(keyword), keyword);
        }
    }

    /// <summary>把“通讯组提醒”里选中的组成员展开成发件人邮箱集合。</summary>
    private HashSet<string> BuildNotifyGroupEmailSet()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!_config.Data.SettingsPages.ContactGroupsPage ||
            !_config.Data.NotifyGroupFilterEnabled ||
            _config.Data.NotifyContactGroupIds.Count == 0)
        {
            return result;
        }

        var resolved = ContactGroupResolver.Resolve(
            _config.Data.NotifyContactGroupIds,
            _config.Data.ContactGroups);
        foreach (var member in resolved.Members)
        {
            result.Add(member.Email);
        }

        return result;
    }

    private (bool Hit, string? Keyword) MatchKeyword(MailMessage mail)
    {
        var rules = _config.Data.KeywordRules.Where(rule => rule.Enabled).ToList();
        if (rules.Count == 0)
        {
            // 未配置关键词：默认全量提醒
            return (true, null);
        }

        var candidate = new MailCandidate(mail.SenderName, mail.SenderEmail, mail.Subject, mail.TextBody);
        foreach (var rule in rules)
        {
            if (KeywordMatcher.Matches(candidate, new[] { rule }))
            {
                return (true, rule.Keyword);
            }
        }

        return (false, null);
    }

    /// <summary>在 UI 线程上执行操作。已在 UI 线程则直接执行，否则通过 Dispatcher 投递。</summary>
    private void RunOnUiThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            SafeInvoke(action);
            return;
        }

        // 应用退出时 Dispatcher 可能已停止，投递异常忽略即可
        try
        {
            Dispatcher.UIThread.Post(() => SafeInvoke(action));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "向 UI 线程投递操作失败");
        }
    }

    /// <summary>执行回调并兜底异常，避免 UI 线程未处理异常导致宿主崩溃。</summary>
    private void SafeInvoke(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "UI 线程提醒回调执行失败");
        }
    }

    /// <summary>日志脱敏：保留首字符与域名。</summary>
    private static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return "(未知)";

        var at = email.IndexOf('@');
        if (at <= 1) return "***";

        return $"{email[0]}***{email[at..]}";
    }

    /// <summary>在 UI 线程上广播同步状态（供 UI 展示）。</summary>
    private void RaiseSyncStatus(string text) =>
        RunOnUiThread(() => SyncStatusChanged?.Invoke(this, text));
}