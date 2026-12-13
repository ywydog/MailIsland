using ClassIsland.Shared.Helpers;
using MailIsland.Logic.Config;
using MailIsland.Logic.Security;
using MailIsland.Logic.Shared;
using MailIsland.Shared;
using MailIsland.Storage;
using Microsoft.Extensions.Logging;

namespace MailIsland.ConfigHandlers;

/// <summary>
/// 邮箱插件配置处理器。
/// <para>持久化时对隐私字段（邮箱地址、显示名、关键词）及授权码做带盐加密，
/// 内存中的 <see cref="Data"/> 保持明文供界面绑定与服务使用。</para>
/// </summary>
public sealed class MailIslandConfigHandler
{
    private readonly string _configPath;
    private readonly ICredentialProtector _protector;
    private readonly ILogger<MailIslandConfigHandler> _logger;
    private bool _needsSave;

    public MailIslandConfigHandler(ILogger<MailIslandConfigHandler> logger)
    {
        _logger = logger;
        _configPath = Path.Combine(GlobalConstants.PluginConfigFolder, "MailIslandConfig.json");
        var salt = SaltProvider.GetOrCreate(GlobalConstants.PluginConfigFolder, logger);
        _protector = CreateProtector(salt);
        Data = Load();

        // 旧版本明文/无盐密文在加载时已转换，落盘一次完成迁移
        if (_needsSave) Save();
    }

    public MailIslandConfigData Data { get; private set; }

    /// <summary>获取当前凭据保护器（供 UI 设置授权码，以及加密本地邮件缓存）。</summary>
    public ICredentialProtector Protector => _protector;

    /// <summary>保存配置：隐私字段加密后写入磁盘；返回是否成功。</summary>
    public bool Save()
    {
        try
        {
            ConfigureFileHelper.SaveConfig(_configPath, BuildEncryptedSnapshot());
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "保存邮箱插件配置失败");
            return false;
        }
    }

    /// <summary>记住用户最后选择的账号，供邮件页与发件箱页恢复。</summary>
    public void SetSelectedAccount(string accountId)
    {
        var changed = false;
        foreach (var account in Data.Accounts)
        {
            var selected = account.Id == accountId;
            if (account.IsSelected == selected) continue;

            account.IsSelected = selected;
            changed = true;
        }

        if (changed) Save();
    }

    private static ICredentialProtector CreateProtector(byte[]? salt) =>
        OperatingSystem.IsWindows()
            ? new WindowsCredentialProtector(salt)
            : new NullCredentialProtector();

    private MailIslandConfigData Load()
    {
        var data = ConfigureFileHelper.LoadConfig<MailIslandConfigData>(_configPath);

        foreach (var acc in data.Accounts)
        {
            acc.Email = Unprotect(acc.Email, ref _needsSave);
            acc.DisplayName = Unprotect(acc.DisplayName, ref _needsSave);
            acc.Signature = Unprotect(acc.Signature, ref _needsSave);
            acc.EncryptedPassword = MigratePassword(acc.EncryptedPassword);
        }

        foreach (var rule in data.KeywordRules)
        {
            rule.Keyword = Unprotect(rule.Keyword, ref _needsSave);
        }

        data.SettingsPages ??= new MailIslandPageSettings();
        if (data.SettingsPages.Normalize())
        {
            _needsSave = true;
        }

        if (!data.SettingsPages.ContactGroupsPage && data.NotifyGroupFilterEnabled)
        {
            data.NotifyGroupFilterEnabled = false;
            _needsSave = true;
        }

        if (!Enum.IsDefined(data.NotificationChannel))
        {
            data.NotificationChannel = NotificationChannelKind.ClassIsland;
            _needsSave = true;
        }

        data.NotificationChannels ??= new List<NotificationChannelKind>();
        data.MessageWindow ??= new MessageWindowSettings();
        data.MessageWindow.Normalize();
        // 旧版只有消息窗口开关，把它迁移到统一的提醒渠道配置
        if (data.NotificationChannels.Count == 0 &&
            data.MessageWindow.Enabled &&
            data.NotificationChannel == NotificationChannelKind.ClassIsland)
        {
            data.NotificationChannel = NotificationChannelKind.MessageWindow;
            _needsSave = true;
        }

        if (data.NormalizeNotificationChannels())
        {
            _needsSave = true;
        }

        data.MessageWindow.Enabled =
            data.GetNotificationChannels().Contains(NotificationChannelKind.MessageWindow);
        foreach (var rule in data.MessageWindow.TypeRules)
        {
            rule.SubjectKeyword = Unprotect(rule.SubjectKeyword, ref _needsSave);
        }

        data.ContactGroups ??= new List<ContactGroup>();
        foreach (var group in data.ContactGroups)
        {
            group.Name = Unprotect(group.Name, ref _needsSave);
            group.Members ??= new List<ContactGroupMember>();
            foreach (var member in group.Members)
            {
                member.Name = Unprotect(member.Name, ref _needsSave);
                member.Email = Unprotect(member.Email, ref _needsSave);
            }
        }

        data.NotifyContactGroupIds ??= new List<string>();
        var validGroupIds = data.ContactGroups.Select(group => group.Id).ToHashSet(StringComparer.Ordinal);
        var beforeGroupIdCount = data.NotifyContactGroupIds.Count;
        data.NotifyContactGroupIds = data.NotifyContactGroupIds
            .Where(validGroupIds.Contains)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (data.NotifyContactGroupIds.Count != beforeGroupIdCount)
        {
            _needsSave = true;
        }

        MigrateQuietHours(data);

        if (_needsSave)
        {
            _logger.LogInformation("检测到旧版明文或无盐字段，将按新盐重新加密保存");
        }

        return data;
    }

    /// <summary>把旧版单时段配置迁移为时段列表；列表已有内容时保持不变。</summary>
    private void MigrateQuietHours(MailIslandConfigData data)
    {
        if (data.QuietHoursPeriods.Count > 0) return;
        if (string.IsNullOrWhiteSpace(data.QuietHoursStart) ||
            string.IsNullOrWhiteSpace(data.QuietHoursEnd))
        {
            return;
        }

        data.QuietHoursPeriods.Add(new QuietHoursPeriod
        {
            Start = data.QuietHoursStart,
            End = data.QuietHoursEnd,
        });
        _needsSave = true;
    }

    /// <summary>构造用于落盘的快照，隐私字段全部替换为密文。</summary>
    private MailIslandConfigData BuildEncryptedSnapshot() => new()
    {
        PollIntervalMinutes = Data.PollIntervalMinutes,
        MailCountLimit = Data.MailCountLimit,
        NotifyEnabled = Data.NotifyEnabled,
        NotificationChannel = Data.NotificationChannel,
        NotificationChannels = Data.GetNotificationChannels().ToList(),
        SettingsPages = Data.SettingsPages.Clone(),
        NotifyGroupFilterEnabled = Data.NotifyGroupFilterEnabled,
        NotifyContactGroupIds = Data.NotifyContactGroupIds.ToList(),
        OverlayContentKind = Data.OverlayContentKind,
        MaskContentKind = Data.MaskContentKind,
        DisplayMode = Data.DisplayMode,
        StaticDisplaySeconds = Data.StaticDisplaySeconds,
        ScrollCharsPerSecond = Data.ScrollCharsPerSecond,
        NotificationSpeechEnabled = Data.NotificationSpeechEnabled,
        LoadBodyImages = Data.LoadBodyImages,
        SaveSentCopy = Data.SaveSentCopy,
        NotifySummaryMode = Data.NotifySummaryMode,
        QuietHoursEnabled = Data.QuietHoursEnabled,
        // 旧版本只认单时段字段，落盘时同步第一段，保证降级后仍能免打扰
        QuietHoursStart = Data.QuietHoursPeriods.FirstOrDefault()?.Start ?? "",
        QuietHoursEnd = Data.QuietHoursPeriods.FirstOrDefault()?.End ?? "",
        QuietHoursPeriods = Data.QuietHoursPeriods.Select(p => new QuietHoursPeriod
        {
            Start = p.Start,
            End = p.End,
            Enabled = p.Enabled,
        }).ToList(),
        QuietDuringClass = Data.QuietDuringClass,
        MessageWindow = BuildMessageWindowSnapshot(Data.MessageWindow),
        Accounts = Data.Accounts.Select(a => new MailAccountSettings
        {
            Id = a.Id,
            DisplayName = Protect(a.DisplayName),
            Email = Protect(a.Email),
            ImapServer = a.ImapServer,
            ImapPort = a.ImapPort,
            ImapUseSsl = a.ImapUseSsl,
            SmtpServer = a.SmtpServer,
            SmtpPort = a.SmtpPort,
            SmtpUseSsl = a.SmtpUseSsl,
            EncryptedPassword = a.EncryptedPassword,
            Enabled = a.Enabled,
            IsSelected = a.IsSelected,
            NotifyEnabled = a.NotifyEnabled,
            Signature = Protect(a.Signature),
            QuoteOriginal = a.QuoteOriginal,
        }).ToList(),
        KeywordRules = Data.KeywordRules.Select(r => new KeywordRule
        {
            Keyword = Protect(r.Keyword),
            Scope = r.Scope,
            Enabled = r.Enabled,
        }).ToList(),
        ContactGroups = Data.ContactGroups.Select(g => new ContactGroup
        {
            Id = g.Id,
            Name = Protect(g.Name),
            Members = g.Members.Select(m => new ContactGroupMember
            {
                Id = m.Id,
                Name = Protect(m.Name),
                Email = Protect(m.Email),
            }).ToList(),
        }).ToList(),
    };

    private string Protect(string value) =>
        string.IsNullOrEmpty(value) ? "" : _protector.Encrypt(value);

    /// <summary>构造消息窗口配置快照，并按关键词规则的方式加密主题关键词。</summary>
    private MessageWindowSettings BuildMessageWindowSnapshot(MessageWindowSettings source)
    {
        var snapshot = source.Clone();
        snapshot.Enabled = Data.GetNotificationChannels().Contains(NotificationChannelKind.MessageWindow);
        foreach (var rule in snapshot.TypeRules)
        {
            rule.SubjectKeyword = Protect(rule.SubjectKeyword);
        }

        return snapshot;
    }

    /// <summary>
    /// 解密字段。旧版本明文（非 Base64 形态）原样返回并标记需要重新加密；
    /// 看起来是密文却解不开（盐丢失/文件损坏）时返回空，避免把乱码当成内容回显。
    /// </summary>
    private string Unprotect(string value, ref bool needsSave)
    {
        if (string.IsNullOrEmpty(value)) return "";

        if (!LooksLikeCipher(value))
        {
            needsSave = true;
            return value;
        }

        try
        {
            return _protector.Decrypt(value);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "隐私字段解密失败，已留空等待重新填写");
            return "";
        }
    }

    private static bool LooksLikeCipher(string value) =>
        value.Length >= 64 && Convert.TryFromBase64String(value, new byte[value.Length], out _);

    /// <summary>授权码：新盐可解则保留；否则尝试旧版无盐密文并按新盐重新加密；都失败则清空待重填。</summary>
    private string MigratePassword(string cipherText)
    {
        if (string.IsNullOrEmpty(cipherText)) return "";

        try
        {
            _protector.Decrypt(cipherText);
            return cipherText;
        }
        catch
        {
            // 继续尝试迁移
        }

        if (!OperatingSystem.IsWindows()) return "";

        try
        {
            var plain = new WindowsCredentialProtector().Decrypt(cipherText);
            _needsSave = true;
            _logger.LogInformation("已把旧版无盐授权码迁移为带盐加密");
            return _protector.Encrypt(plain);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "授权码解密失败，已清空等待重新填写");
            return "";
        }
    }
}
