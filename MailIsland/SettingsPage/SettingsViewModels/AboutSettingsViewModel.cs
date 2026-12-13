using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;
using MailIsland.Shared;

namespace MailIsland.SettingsPage.SettingsViewModels;

/// <summary>关于页：版本、作者、页面注册与 README 入口。</summary>
public partial class AboutSettingsViewModel : ObservableObject
{
    public const string BannerUrl =
        "https://raw.githubusercontent.com/ywydog/MailIsland/an/docs/assets/banner.png";

    public const string RepositoryUrl = "https://github.com/ywydog/MailIsland";
    public const string SystemToolsUrl = "https://github.com/Programmer-MrWang/SystemTools";
    public const string ThunderbirdAndroidUrl = "https://github.com/thunderbird/thunderbird-android";

    private const string InboxPageId = "inbox";
    private const string AccountPageId = "account";
    private const string SentPageId = "sent";
    private const string NotifyPageId = "notify";
    private const string ContactGroupsPageId = "contact-groups";
    private const string CommandLibraryPageId = "commands";

    private readonly MailIslandConfigHandler _config;

    [ObservableProperty] private bool _isPageDrawerOpen;
    [ObservableProperty] private string _pageSearchText = "";

    public AboutSettingsViewModel(MailIslandConfigHandler config)
    {
        _config = config;
        ReloadPageOptions();
    }

    public string Version { get; } = ReadVersion();

    public string Author => "ywydog";

    public string Copyright => $"Copyright © {DateTime.Now.Year} ywydog";

    public string LicenseText => "Licensed under GNU GPLv3";

    public ObservableCollection<PageOptionViewModel> PageOptions { get; } = new();

    public ObservableCollection<PageOptionViewModel> VisiblePageOptions { get; } = new();

    public bool IsPageSearchEmpty => VisiblePageOptions.Count == 0;

    public string EnabledPagesSummary
    {
        get
        {
            var pages = _config.Data.SettingsPages;
            var names = new List<string> { "收件箱" };
            if (pages.AccountPage) names.Add("账号");
            if (pages.SentPage) names.Add("发件箱");
            if (pages.NotifyPage) names.Add("消息提醒");
            if (pages.ContactGroupsPage) names.Add("通讯组");
            if (pages.ContactGroupsPage && pages.CommandLibraryPage) names.Add("指令库");
            names.Add("关于");
            return $"当前显示：{string.Join("、", names)}。";
        }
    }

    public void OpenPageDrawer()
    {
        ReloadPageOptions();
        PageSearchText = "";
        IsPageDrawerOpen = true;
    }

    public void ClosePageDrawer() => IsPageDrawerOpen = false;

    public void ApplyPageSettings()
    {
        var contactGroups = FindOption(ContactGroupsPageId);
        var commands = FindOption(CommandLibraryPageId);
        if (contactGroups is { IsEnabled: false } && commands is { IsEnabled: true })
        {
            commands.IsEnabled = false;
        }

        var pages = _config.Data.SettingsPages;
        pages.AccountPage = FindOption(AccountPageId)?.IsEnabled ?? pages.AccountPage;
        pages.SentPage = FindOption(SentPageId)?.IsEnabled ?? pages.SentPage;
        pages.NotifyPage = FindOption(NotifyPageId)?.IsEnabled ?? pages.NotifyPage;
        pages.ContactGroupsPage = contactGroups?.IsEnabled ?? pages.ContactGroupsPage;
        pages.CommandLibraryPage = commands?.IsEnabled ?? pages.CommandLibraryPage;
        pages.Normalize();

        if (!pages.ContactGroupsPage)
        {
            _config.Data.NotifyGroupFilterEnabled = false;
        }

        _config.Save();
        IsPageDrawerOpen = false;
        OnPropertyChanged(nameof(EnabledPagesSummary));
    }

    partial void OnPageSearchTextChanged(string value) => RefreshVisiblePageOptions();

    private void ReloadPageOptions()
    {
        PageOptions.Clear();
        var pages = _config.Data.SettingsPages;

        AddFixedPage(InboxPageId, "收件箱", "固定显示，不可关闭。");
        AddPage(AccountPageId, "账号", "管理邮箱账号、授权码与连接预设。", pages.AccountPage);
        AddPage(SentPageId, "发件箱", "浏览已发送邮件与写新邮件。", pages.SentPage);
        AddPage(NotifyPageId, "消息提醒", "关键词、免打扰与提醒渠道入口。", pages.NotifyPage);
        AddPage(ContactGroupsPageId, "通讯组", "按组管理收件人，供指令库和通讯组提醒使用。", pages.ContactGroupsPage);
        AddPage(CommandLibraryPageId, "指令库", "按邮件主题匹配并执行行动。", pages.CommandLibraryPage);
        AddFixedPage("about", "关于", "固定显示，不可关闭。");

        SynchronizeDependencies();
        RefreshVisiblePageOptions();
        OnPropertyChanged(nameof(EnabledPagesSummary));
    }

    private void AddFixedPage(string id, string name, string description) =>
        PageOptions.Add(new PageOptionViewModel(id, name, description, true, false, OnPageOptionChanged));

    private void AddPage(string id, string name, string description, bool enabled) =>
        PageOptions.Add(new PageOptionViewModel(id, name, description, enabled, true, OnPageOptionChanged));

    private void OnPageOptionChanged(PageOptionViewModel option) => SynchronizeDependencies();

    private void SynchronizeDependencies()
    {
        var contactGroups = FindOption(ContactGroupsPageId);
        var commands = FindOption(CommandLibraryPageId);
        if (contactGroups is null || commands is null)
        {
            return;
        }

        if (!contactGroups.IsEnabled)
        {
            if (commands.IsEnabled) commands.IsEnabled = false;
            commands.CanToggle = false;
            commands.Description = "需要先启用通讯组；关闭通讯组时会自动关闭。";
        }
        else
        {
            commands.CanToggle = true;
            commands.Description = "按邮件主题匹配并执行行动。";
        }
    }

    private void RefreshVisiblePageOptions()
    {
        var keyword = PageSearchText.Trim();
        VisiblePageOptions.Clear();
        foreach (var option in PageOptions)
        {
            if (keyword.Length == 0 ||
                option.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                option.Description.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                VisiblePageOptions.Add(option);
            }
        }

        OnPropertyChanged(nameof(IsPageSearchEmpty));
    }

    private PageOptionViewModel? FindOption(string id) =>
        PageOptions.FirstOrDefault(option => option.Id == id);

    private static string ReadVersion()
    {
        try
        {
            var path = Path.Combine(GlobalConstants.PluginFolder, "version.json");
            if (!File.Exists(path))
            {
                return "1.0.0.0";
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("Version", out var version)
                ? version.GetString() ?? "1.0.0.0"
                : "1.0.0.0";
        }
        catch
        {
            return "1.0.0.0";
        }
    }
}

/// <summary>页面注册抽屉中的一项。</summary>
public partial class PageOptionViewModel : ObservableObject
{
    private readonly Action<PageOptionViewModel> _changed;

    public PageOptionViewModel(
        string id,
        string name,
        string description,
        bool isEnabled,
        bool canToggle,
        Action<PageOptionViewModel> changed)
    {
        Id = id;
        Name = name;
        _description = description;
        _isEnabled = isEnabled;
        _canToggle = canToggle;
        _changed = changed;
    }

    public string Id { get; }

    public string Name { get; }

    [ObservableProperty] private string _description;

    [ObservableProperty] private bool _isEnabled;

    [ObservableProperty] private bool _canToggle;

    partial void OnIsEnabledChanged(bool value) => _changed(this);
}
