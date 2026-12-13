using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;
using MailIsland.Logic.Shared;

namespace MailIsland.SettingsPage.SettingsViewModels;

/// <summary>“消息窗口”独立设置页的 ViewModel。</summary>
public partial class MessageWindowSettingsViewModel : ObservableObject
{
    private readonly MailIslandConfigHandler _config;

    [ObservableProperty] private bool _classIslandChannelEnabled;
    [ObservableProperty] private bool _messageWindowChannelEnabled;
    [ObservableProperty] private bool _windowsToastChannelEnabled;
    [ObservableProperty] private int _displaySeconds;
    [ObservableProperty] private bool _autoScroll;
    [ObservableProperty] private int _windowWidth;
    [ObservableProperty] private int _windowHeight;
    [ObservableProperty] private string _acknowledgeText = "";
    [ObservableProperty] private bool _downloadAttachmentsOnAcknowledge;
    [ObservableProperty] private bool _speechEnabled;
    [ObservableProperty] private string _defaultSpeechText = "";
    [ObservableProperty] private string _status = "修改后会即时保存。";

    public MessageWindowSettingsViewModel(MailIslandConfigHandler config)
    {
        _config = config;
        var settings = config.Data.MessageWindow;
        settings.Normalize();

        var channels = config.Data.GetNotificationChannels();
        _classIslandChannelEnabled = channels.Contains(NotificationChannelKind.ClassIsland);
        _messageWindowChannelEnabled = channels.Contains(NotificationChannelKind.MessageWindow);
        _windowsToastChannelEnabled = channels.Contains(NotificationChannelKind.WindowsToast);
        _displaySeconds = settings.DisplaySeconds;
        _autoScroll = settings.AutoScroll;
        _windowWidth = settings.WindowWidth;
        _windowHeight = settings.WindowHeight;
        _acknowledgeText = settings.AcknowledgeText;
        _downloadAttachmentsOnAcknowledge = settings.DownloadAttachmentsOnAcknowledge;
        _speechEnabled = settings.SpeechEnabled;
        _defaultSpeechText = settings.DefaultSpeechText;

        TypeRules = new ObservableCollection<MessageTypeRuleViewModel>(
            settings.TypeRules.Select(rule => new MessageTypeRuleViewModel(rule, Save)));
    }

    public ObservableCollection<MessageTypeRuleViewModel> TypeRules { get; }

    /// <summary>提醒渠道切换后通知页面显示 Toast。</summary>
    public event EventHandler<string>? NotificationChannelChanged;

    public string NotificationChannelSummary =>
        string.Join("、", GetSelectedChannels().Select(GetChannelName));

    public string NotificationChannelDescription => ClassIslandChannelEnabled
        ? "已启用 ClassIsland 提醒：下方的遮罩标题、正文层显示、显示方式和语音朗读会作用于 ClassIsland 渠道。"
        : "未启用 ClassIsland 提醒：下方的遮罩标题、正文层显示、显示方式和语音朗读不会生效。";

    private bool _syncingChannels;

    partial void OnClassIslandChannelEnabledChanged(bool value) =>
        SetChannel(NotificationChannelKind.ClassIsland, value);

    partial void OnMessageWindowChannelEnabledChanged(bool value) =>
        SetChannel(NotificationChannelKind.MessageWindow, value);

    partial void OnWindowsToastChannelEnabledChanged(bool value) =>
        SetChannel(NotificationChannelKind.WindowsToast, value);

    /// <summary>更新单个提醒渠道的启用状态；至少保留一个渠道。</summary>
    private void SetChannel(NotificationChannelKind kind, bool enabled)
    {
        if (_syncingChannels)
        {
            return;
        }

        var channels = _config.Data.GetNotificationChannels().ToList();
        if (enabled)
        {
            if (channels.Contains(kind))
            {
                return;
            }

            channels.Add(kind);
        }
        else
        {
            channels.Remove(kind);
            if (channels.Count == 0)
            {
                _syncingChannels = true;
                SetChannelOption(kind, true);
                _syncingChannels = false;
                Status = "至少需要保留一个提醒渠道。";
                return;
            }
        }

        ApplyChannels(channels);
    }

    private void ApplyChannels(IReadOnlyCollection<NotificationChannelKind> channels)
    {
        var ordered = new[]
        {
            NotificationChannelKind.ClassIsland,
            NotificationChannelKind.MessageWindow,
            NotificationChannelKind.WindowsToast,
        }.Where(channels.Contains).ToList();

        _syncingChannels = true;
        ClassIslandChannelEnabled = ordered.Contains(NotificationChannelKind.ClassIsland);
        MessageWindowChannelEnabled = ordered.Contains(NotificationChannelKind.MessageWindow);
        WindowsToastChannelEnabled = ordered.Contains(NotificationChannelKind.WindowsToast);
        _syncingChannels = false;

        _config.Data.NotificationChannels = ordered;
        // 同步旧版单渠道字段，保证降级到旧版本时仍有一个可用渠道。
        _config.Data.NotificationChannel = ordered[0];
        _config.Data.MessageWindow.Enabled =
            ordered.Contains(NotificationChannelKind.MessageWindow);

        OnPropertyChanged(nameof(NotificationChannelSummary));
        OnPropertyChanged(nameof(NotificationChannelDescription));
        Save();
        Status = $"提醒渠道已更新为：{NotificationChannelSummary}。";
        NotificationChannelChanged?.Invoke(this, Status);
    }

    private void SetChannelOption(NotificationChannelKind kind, bool value)
    {
        switch (kind)
        {
            case NotificationChannelKind.MessageWindow:
                MessageWindowChannelEnabled = value;
                break;
            case NotificationChannelKind.WindowsToast:
                WindowsToastChannelEnabled = value;
                break;
            default:
                ClassIslandChannelEnabled = value;
                break;
        }
    }

    private IReadOnlyList<NotificationChannelKind> GetSelectedChannels()
    {
        var channels = new List<NotificationChannelKind>();
        if (ClassIslandChannelEnabled) channels.Add(NotificationChannelKind.ClassIsland);
        if (MessageWindowChannelEnabled) channels.Add(NotificationChannelKind.MessageWindow);
        if (WindowsToastChannelEnabled) channels.Add(NotificationChannelKind.WindowsToast);
        return channels;
    }

    private static string GetChannelName(NotificationChannelKind channel) => channel switch
    {
        NotificationChannelKind.MessageWindow => "消息窗口",
        NotificationChannelKind.WindowsToast => "Windows 通知",
        _ => "ClassIsland 提醒",
    };

    partial void OnDisplaySecondsChanged(int value)
    {
        var clamped = Math.Clamp(
            value,
            MessageWindowSettings.MinDisplaySeconds,
            MessageWindowSettings.MaxDisplaySeconds);
        if (clamped != value)
        {
            DisplaySeconds = clamped;
            return;
        }

        Save();
    }

    partial void OnAutoScrollChanged(bool value) => Save();

    partial void OnWindowWidthChanged(int value)
    {
        var clamped = Math.Clamp(
            value,
            MessageWindowSettings.MinWindowWidth,
            MessageWindowSettings.MaxWindowWidth);
        if (clamped != value)
        {
            WindowWidth = clamped;
            return;
        }

        Save();
    }

    partial void OnWindowHeightChanged(int value)
    {
        var clamped = Math.Clamp(
            value,
            MessageWindowSettings.MinWindowHeight,
            MessageWindowSettings.MaxWindowHeight);
        if (clamped != value)
        {
            WindowHeight = clamped;
            return;
        }

        Save();
    }

    partial void OnAcknowledgeTextChanged(string value) => Save();

    partial void OnDownloadAttachmentsOnAcknowledgeChanged(bool value) => Save();

    partial void OnSpeechEnabledChanged(bool value) => Save();

    partial void OnDefaultSpeechTextChanged(string value) => Save();

    /// <summary>把界面值回写到配置并落盘。</summary>
    public void Save()
    {
        var settings = _config.Data.MessageWindow;
        settings.DisplaySeconds = DisplaySeconds;
        settings.AutoScroll = AutoScroll;
        settings.WindowWidth = WindowWidth;
        settings.WindowHeight = WindowHeight;
        settings.AcknowledgeText = AcknowledgeText;
        settings.DownloadAttachmentsOnAcknowledge = DownloadAttachmentsOnAcknowledge;
        settings.SpeechEnabled = SpeechEnabled;
        settings.DefaultSpeechText = DefaultSpeechText;
        settings.TypeRules = TypeRules.Select(rule => rule.Model).ToList();
        settings.Normalize();
        _config.Save();
    }

    public void AddTypeRule()
    {
        var model = new MessageTypeRule { Name = "新类型", SubjectKeyword = "" };
        TypeRules.Add(new MessageTypeRuleViewModel(model, Save));
        Save();
        Status = "已添加消息类型，请填写主题关键词。";
    }

    public void RemoveTypeRule(MessageTypeRuleViewModel rule)
    {
        TypeRules.Remove(rule);
        Save();
        Status = "已删除消息类型。";
    }

    public void ResetWindowSize()
    {
        WindowWidth = MessageWindowSettings.DefaultWindowWidth;
        WindowHeight = MessageWindowSettings.DefaultWindowHeight;
        Status = "已恢复默认窗口大小。";
    }
}

/// <summary>单条消息类型规则的编辑项，修改即回写配置。</summary>
public sealed partial class MessageTypeRuleViewModel : ObservableObject
{
    private readonly Action _onChanged;

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _subjectKeyword = "";
    [ObservableProperty] private string _speechText = "";
    [ObservableProperty] private bool _enabled;

    public MessageTypeRuleViewModel(MessageTypeRule model, Action onChanged)
    {
        Model = model;
        _onChanged = onChanged;
        _name = model.Name;
        _subjectKeyword = model.SubjectKeyword;
        _speechText = model.SpeechText;
        _enabled = model.Enabled;
    }

    public MessageTypeRule Model { get; }

    partial void OnNameChanged(string value)
    {
        Model.Name = value ?? "";
        _onChanged();
    }

    partial void OnSubjectKeywordChanged(string value)
    {
        Model.SubjectKeyword = value ?? "";
        _onChanged();
    }

    partial void OnSpeechTextChanged(string value)
    {
        Model.SpeechText = value ?? "";
        _onChanged();
    }

    partial void OnEnabledChanged(bool value)
    {
        Model.Enabled = value;
        _onChanged();
    }
}
