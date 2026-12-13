using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using MailIsland.ConfigHandlers;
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

    private readonly MailIslandConfigHandler _config;
    private bool _applyingPageSettings;

    [ObservableProperty] private bool _accountPageEnabled;
    [ObservableProperty] private bool _sentPageEnabled;
    [ObservableProperty] private bool _notifyPageEnabled;
    [ObservableProperty] private bool _contactGroupsPageEnabled;
    [ObservableProperty] private bool _commandLibraryPageEnabled;
    [ObservableProperty] private string _status = "页面注册修改后需重启 ClassIsland 生效。";

    public AboutSettingsViewModel(MailIslandConfigHandler config)
    {
        _config = config;
        var pages = config.Data.SettingsPages;
        _accountPageEnabled = pages.AccountPage;
        _sentPageEnabled = pages.SentPage;
        _notifyPageEnabled = pages.NotifyPage;
        _contactGroupsPageEnabled = pages.ContactGroupsPage;
        _commandLibraryPageEnabled = pages.CommandLibraryPage;
    }

    public string Version { get; } = ReadVersion();

    public string Author => "ywydog";

    public string Copyright => $"Copyright © {DateTime.Now.Year} ywydog";

    public string LicenseText => "Licensed under GNU GPLv3";

    public bool CanEnableCommandLibrary => ContactGroupsPageEnabled;

    /// <summary>页面注册保存结果；参数为是否保存成功。</summary>
    public event EventHandler<bool>? PageSettingsSaved;

    partial void OnAccountPageEnabledChanged(bool value) => ApplyPageSettings();

    partial void OnSentPageEnabledChanged(bool value) => ApplyPageSettings();

    partial void OnNotifyPageEnabledChanged(bool value) => ApplyPageSettings();

    partial void OnContactGroupsPageEnabledChanged(bool value) => ApplyPageSettings();

    partial void OnCommandLibraryPageEnabledChanged(bool value) => ApplyPageSettings();

    private void ApplyPageSettings()
    {
        if (_applyingPageSettings)
        {
            return;
        }

        _applyingPageSettings = true;
        try
        {
            if (!ContactGroupsPageEnabled && CommandLibraryPageEnabled)
            {
                CommandLibraryPageEnabled = false;
            }

            var pages = _config.Data.SettingsPages;
            pages.AccountPage = AccountPageEnabled;
            pages.SentPage = SentPageEnabled;
            pages.NotifyPage = NotifyPageEnabled;
            pages.ContactGroupsPage = ContactGroupsPageEnabled;
            pages.CommandLibraryPage = CommandLibraryPageEnabled;
            pages.Normalize();

            if (!pages.ContactGroupsPage)
            {
                _config.Data.NotifyGroupFilterEnabled = false;
            }

            var saved = _config.Save();
            OnPropertyChanged(nameof(CanEnableCommandLibrary));
            Status = saved
                ? "页面注册已保存，重启 ClassIsland 后生效。"
                : "页面注册保存失败，请检查配置文件权限或磁盘空间。";
            PageSettingsSaved?.Invoke(this, saved);
        }
        finally
        {
            _applyingPageSettings = false;
        }
    }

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
