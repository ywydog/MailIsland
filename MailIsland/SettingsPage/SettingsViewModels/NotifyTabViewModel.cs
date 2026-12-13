using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;
using MailIsland.Logic.Contacts;
using MailIsland.Logic.Shared;

namespace MailIsland.SettingsPage.SettingsViewModels;

/// <summary>消息提醒页 ViewModel。</summary>
public partial class NotifyTabViewModel : ObservableObject
{
    private readonly MailIslandConfigHandler _config;

    [ObservableProperty] private bool _notifyEnabled;
    [ObservableProperty] private bool _notifyGroupFilterEnabled;
    [ObservableProperty] private int _pollIntervalMinutes;
    [ObservableProperty] private int _mailCountLimit;
    [ObservableProperty] private OverlayContentKind _overlayContentKind;
    [ObservableProperty] private NotificationMaskKind _maskContentKind;
    [ObservableProperty] private NotificationDisplayMode _displayMode;
    [ObservableProperty] private int _staticDisplaySeconds;
    [ObservableProperty] private int _scrollCharsPerSecond;
    [ObservableProperty] private bool _notificationSpeechEnabled;
    [ObservableProperty] private bool _notifySummaryMode;
    [ObservableProperty] private bool _quietHoursEnabled;
    [ObservableProperty] private bool _quietDuringClass;
    [ObservableProperty] private string _status = "";

    public NotifyTabViewModel(MailIslandConfigHandler config)
    {
        _config = config;
        Keywords = new ObservableCollection<KeywordRule>(config.Data.KeywordRules);
        QuietHoursPeriods = new ObservableCollection<QuietHoursPeriodViewModel>(
            config.Data.QuietHoursPeriods.Select(p => new QuietHoursPeriodViewModel(p, SaveQuietHours)));

        _notifyEnabled = config.Data.NotifyEnabled;
        _notifyGroupFilterEnabled = config.Data.NotifyGroupFilterEnabled;
        _pollIntervalMinutes = config.Data.PollIntervalMinutes;
        _mailCountLimit = config.Data.MailCountLimit;
        _overlayContentKind = config.Data.OverlayContentKind;
        _maskContentKind = config.Data.MaskContentKind;
        _displayMode = config.Data.DisplayMode;
        _staticDisplaySeconds = config.Data.StaticDisplaySeconds;
        _scrollCharsPerSecond = config.Data.ScrollCharsPerSecond;
        _notificationSpeechEnabled = config.Data.NotificationSpeechEnabled;
        _notifySummaryMode = config.Data.NotifySummaryMode;
        _quietHoursEnabled = config.Data.QuietHoursEnabled;
        _quietDuringClass = config.Data.QuietDuringClass;

        ReloadNotifyGroups();
    }

    public ObservableCollection<KeywordRule> Keywords { get; }

    public ObservableCollection<NotifyGroupOptionViewModel> NotifyGroupOptions { get; } = new();

    public int SelectedNotifyGroupCount => _config.Data.NotifyContactGroupIds.Count;

    public int SelectedNotifyRecipientCount =>
        ContactGroupResolver.Resolve(
            _config.Data.NotifyContactGroupIds,
            _config.Data.ContactGroups).Members.Count;

    public string NotifyGroupSummary =>
        $"已选 {SelectedNotifyGroupCount} 个通讯组，共 {SelectedNotifyRecipientCount} 位收件人。";

    public string NotifyGroupHint
    {
        get
        {
            if (!NotifyGroupFilterEnabled)
            {
                return "关闭时，通讯组过滤不生效，新邮件仍按关键词规则提醒。";
            }

            if (SelectedNotifyGroupCount == 0)
            {
                return "请至少选择一个通讯组；未选择时不会启用过滤。";
            }

            return SelectedNotifyRecipientCount == 0
                ? "所选通讯组中没有可用的邮箱，将不会提醒。"
                : "仅提醒这些通讯组成员发来的新邮件；关键词规则仍会继续筛选。";
        }
    }

    public ObservableCollection<QuietHoursPeriodViewModel> QuietHoursPeriods { get; }

    public Array MatchScopes => Enum.GetValues(typeof(KeywordMatchScope));

    /// <summary>当前启用的提醒渠道名称。</summary>
    public string NotificationChannelSummary =>
        string.Join("、", _config.Data.GetNotificationChannels().Select(channel => channel switch
        {
            NotificationChannelKind.MessageWindow => "消息窗口",
            NotificationChannelKind.WindowsToast => "Windows 通知",
            _ => "ClassIsland 提醒",
        }));

    /// <summary>只有启用 ClassIsland 渠道时，遮罩、正文层和语音朗读才会生效。</summary>
    public bool IsClassIslandChannel =>
        _config.Data.GetNotificationChannels().Contains(NotificationChannelKind.ClassIsland);

    /// <summary>通讯组页面关闭后，提醒页不再显示通讯组过滤。</summary>
    public bool ContactGroupsEnabled => _config.Data.SettingsPages.ContactGroupsPage;

    /// <summary>正文层显示选项的中文名，顺序与 <see cref="OverlayContentKind"/> 一致。</summary>
    public string[] OverlayContentKindNames => ["发件人 + 主题", "邮件正文", "仅主题", "仅发件人"];

    /// <summary>遮罩显示选项的中文名，顺序与 <see cref="NotificationMaskKind"/> 一致。</summary>
    public string[] MaskContentKindNames => ["账号名 + 新邮件", "邮件主题", "发件人"];

    /// <summary>显示方式选项的中文名，顺序与 <see cref="NotificationDisplayMode"/> 一致。</summary>
    public string[] DisplayModeNames => ["自动（长文本滚动）", "始终静态", "始终滚动"];

    partial void OnNotifyEnabledChanged(bool value) { _config.Data.NotifyEnabled = value; _config.Save(); }

    partial void OnPollIntervalMinutesChanged(int value)
    {
        var clamped = Math.Clamp(value, 1, 1440);
        if (clamped != value)
        {
            PollIntervalMinutes = clamped;
            return;
        }

        _config.Data.PollIntervalMinutes = clamped;
        _config.Save();
    }

    partial void OnMailCountLimitChanged(int value)
    {
        var clamped = Math.Clamp(value, 1, 500);
        if (clamped != value)
        {
            MailCountLimit = clamped;
            return;
        }

        _config.Data.MailCountLimit = clamped;
        _config.Save();
    }

    partial void OnOverlayContentKindChanged(OverlayContentKind value)
    {
        _config.Data.OverlayContentKind = value;
        _config.Save();
    }

    partial void OnMaskContentKindChanged(NotificationMaskKind value)
    {
        _config.Data.MaskContentKind = value;
        _config.Save();
    }

    partial void OnDisplayModeChanged(NotificationDisplayMode value)
    {
        _config.Data.DisplayMode = value;
        _config.Save();
    }

    partial void OnStaticDisplaySecondsChanged(int value)
    {
        var clamped = Math.Clamp(value, 3, 120);
        if (clamped != value)
        {
            StaticDisplaySeconds = clamped;
            return;
        }

        _config.Data.StaticDisplaySeconds = clamped;
        _config.Save();
    }

    partial void OnScrollCharsPerSecondChanged(int value)
    {
        var clamped = Math.Clamp(value, 1, 100);
        if (clamped != value)
        {
            ScrollCharsPerSecond = clamped;
            return;
        }

        _config.Data.ScrollCharsPerSecond = clamped;
        _config.Save();
    }

    partial void OnNotificationSpeechEnabledChanged(bool value)
    {
        _config.Data.NotificationSpeechEnabled = value;
        _config.Save();
    }

    partial void OnNotifySummaryModeChanged(bool value)
    {
        _config.Data.NotifySummaryMode = value;
        _config.Save();
    }

    partial void OnQuietHoursEnabledChanged(bool value)
    {
        _config.Data.QuietHoursEnabled = value;
        _config.Save();
    }

    partial void OnQuietDuringClassChanged(bool value)
    {
        _config.Data.QuietDuringClass = value;
        _config.Save();
    }

    partial void OnNotifyGroupFilterEnabledChanged(bool value)
    {
        _config.Data.NotifyGroupFilterEnabled = value;
        _config.Save();
        RaiseNotifyGroupSummaryChanged();
    }

    /// <summary>页面重新显示时刷新渠道与通讯组开关等外部状态。</summary>
    public void RefreshDynamicState()
    {
        OnPropertyChanged(nameof(NotificationChannelSummary));
        OnPropertyChanged(nameof(IsClassIslandChannel));
        OnPropertyChanged(nameof(ContactGroupsEnabled));
        ReloadNotifyGroups();
    }

    /// <summary>重新读取通讯组；从通讯组页回来后也能看到最新的组。</summary>
    public void ReloadNotifyGroups()
    {
        var validIds = _config.Data.ContactGroups
            .Select(group => group.Id)
            .ToHashSet(StringComparer.Ordinal);
        var beforeCount = _config.Data.NotifyContactGroupIds.Count;
        _config.Data.NotifyContactGroupIds = _config.Data.NotifyContactGroupIds
            .Where(validIds.Contains)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (_config.Data.NotifyContactGroupIds.Count != beforeCount)
        {
            _config.Save();
        }

        NotifyGroupOptions.Clear();
        foreach (var group in _config.Data.ContactGroups)
        {
            NotifyGroupOptions.Add(new NotifyGroupOptionViewModel(
                group,
                _config.Data.NotifyContactGroupIds.Contains(group.Id),
                OnNotifyGroupSelectionChanged));
        }

        RaiseNotifyGroupSummaryChanged();
    }

    private void OnNotifyGroupSelectionChanged(string groupId, bool selected)
    {
        if (selected)
        {
            if (!_config.Data.NotifyContactGroupIds.Contains(groupId))
            {
                _config.Data.NotifyContactGroupIds.Add(groupId);
            }
        }
        else
        {
            _config.Data.NotifyContactGroupIds.Remove(groupId);
        }

        _config.Save();
        RaiseNotifyGroupSummaryChanged();
    }

    private void RaiseNotifyGroupSummaryChanged()
    {
        OnPropertyChanged(nameof(SelectedNotifyGroupCount));
        OnPropertyChanged(nameof(SelectedNotifyRecipientCount));
        OnPropertyChanged(nameof(NotifyGroupSummary));
        OnPropertyChanged(nameof(NotifyGroupHint));
    }

    /// <summary>添加一个免打扰时段。</summary>
    public void AddQuietHoursPeriod()
    {
        var period = new QuietHoursPeriod { Start = "22:00", End = "07:00" };
        _config.Data.QuietHoursPeriods.Add(period);
        QuietHoursPeriods.Add(new QuietHoursPeriodViewModel(period, SaveQuietHours));
        SaveQuietHours();
    }

    /// <summary>删除指定免打扰时段。</summary>
    public void RemoveQuietHoursPeriod(QuietHoursPeriodViewModel period)
    {
        _config.Data.QuietHoursPeriods.Remove(period.Model);
        QuietHoursPeriods.Remove(period);
        SaveQuietHours();
    }

    private void SaveQuietHours() => _config.Save();

    /// <summary>添加一条关键词规则。</summary>
    public void AddKeyword()
    {
        Keywords.Add(new KeywordRule { Keyword = "新关键词" });
        SaveKeywords();
    }

    /// <summary>删除指定关键词规则。</summary>
    public void RemoveKeyword(KeywordRule rule)
    {
        Keywords.Remove(rule);
        SaveKeywords();
    }

    /// <summary>关键词列表变更回写并保存。</summary>
    public void SaveKeywords()
    {
        _config.Data.KeywordRules = Keywords.ToList();
        _config.Save();
    }
}

/// <summary>消息提醒页里的一个通讯组选项。</summary>
public sealed class NotifyGroupOptionViewModel : ObservableObject
{
    private readonly Action<string, bool> _changed;
    private bool _isSelected;

    public NotifyGroupOptionViewModel(
        ContactGroup group,
        bool isSelected,
        Action<string, bool> changed)
    {
        Id = group.Id;
        Name = group.Name;
        MemberCount = group.Members.Count;
        _isSelected = isSelected;
        _changed = changed;
    }

    public string Id { get; }

    public string Name { get; }

    public int MemberCount { get; }

    public string DisplayText => $"{Name}（{MemberCount} 位收件人）";

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!SetProperty(ref _isSelected, value))
            {
                return;
            }

            _changed(Id, value);
        }
    }
}

/// <summary>单条免打扰时段的编辑项，修改即回写配置。</summary>
public sealed partial class QuietHoursPeriodViewModel : ObservableObject
{
    private readonly Action _onChanged;

    [ObservableProperty] private TimeSpan? _startTime;
    [ObservableProperty] private TimeSpan? _endTime;
    [ObservableProperty] private bool _enabled;

    public QuietHoursPeriodViewModel(QuietHoursPeriod period, Action onChanged)
    {
        Model = period;
        _onChanged = onChanged;
        _startTime = ParseTime(period.Start);
        _endTime = ParseTime(period.End);
        _enabled = period.Enabled;
    }

    public QuietHoursPeriod Model { get; }

    partial void OnStartTimeChanged(TimeSpan? value)
    {
        if (value is not { } time) return;

        Model.Start = FormatTime(time);
        _onChanged();
    }

    partial void OnEndTimeChanged(TimeSpan? value)
    {
        if (value is not { } time) return;

        Model.End = FormatTime(time);
        _onChanged();
    }

    partial void OnEnabledChanged(bool value)
    {
        Model.Enabled = value;
        _onChanged();
    }

    private static TimeSpan? ParseTime(string? value) =>
        TimeSpan.TryParse(value, out var time) ? time : null;

    private static string FormatTime(TimeSpan time) => $"{time.Hours:00}:{time.Minutes:00}";
}