using System.Net.Http;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Helpers;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Models.UI;
using ClassIsland.Shared;
using FluentAvalonia.UI.Controls;
using Markdown.Avalonia;
using MailIsland.ConfigHandlers;
using MailIsland.SettingsPage.SettingsViewModels;
using MailIsland.Shared;

namespace MailIsland.SettingsPage.Views;

/// <summary>关于页：插件信息、友情链接、页面注册与 README。</summary>
[HidePageTitle]
[SettingsPageInfo("mailisland.settings.about", "关于", FluentIcons.InfoRegular, FluentIcons.InfoRegular)]
public partial class AboutSettingsPage : SettingsPageBase
{
    private static readonly HttpClient HttpClient = CreateHttpClient();
    private Bitmap? _banner;
    private Bitmap? _pluginIcon;

    public AboutSettingsPage()
    {
        InitializeComponent();

        ViewModel = new AboutSettingsViewModel(IAppHost.GetService<MailIslandConfigHandler>());
        DataContext = ViewModel;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        LoadPluginIcon();
    }

    public AboutSettingsViewModel ViewModel { get; }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PageSettingsSaved -= OnPageSettingsSaved;
        ViewModel.PageSettingsSaved += OnPageSettingsSaved;
        await LoadBannerAsync();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PageSettingsSaved -= OnPageSettingsSaved;
        BannerImage.Source = null;
        _banner?.Dispose();
        _banner = null;
    }

    private async Task LoadBannerAsync()
    {
        try
        {
            var bytes = await HttpClient.GetByteArrayAsync(AboutSettingsViewModel.BannerUrl);
            using var stream = new MemoryStream(bytes);
            var bitmap = new Bitmap(stream);
            _banner?.Dispose();
            _banner = bitmap;
            BannerImage.Source = bitmap;
            BannerPanel.IsVisible = true;
        }
        catch
        {
            // 离线时保留标题栏，不显示远程 Banner
            BannerPanel.IsVisible = false;
        }
    }

    private void LoadPluginIcon()
    {
        try
        {
            var path = Path.Combine(GlobalConstants.PluginFolder, "icon.png");
            if (!File.Exists(path))
            {
                return;
            }

            _pluginIcon = new Bitmap(path);
            PluginIcon.Source = _pluginIcon;
        }
        catch
        {
            // 图标缺失不影响关于页其他内容
        }
    }

    private void OnLinkClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string url })
        {
            OpenUrl(url);
        }
    }

    private async void OnOpenReadmeClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var readmePath = Path.Combine(GlobalConstants.PluginFolder, "README.md");
        if (!File.Exists(readmePath))
        {
            var result = await new FAContentDialog
            {
                Title = "README",
                Content = "插件目录中没有找到 README.md，可以前往 GitHub 仓库查看项目说明。",
                PrimaryButtonText = "打开 GitHub 仓库",
                CloseButtonText = "关闭",
                DefaultButton = FAContentDialogButton.Primary
            }.ShowAsync(topLevel);

            if (result == FAContentDialogResult.Primary)
            {
                OpenUrl(AboutSettingsViewModel.RepositoryUrl);
            }

            return;
        }

        try
        {
            var viewer = new MarkdownScrollViewer
            {
                Markdown = File.ReadAllText(readmePath),
                Engine = MarkdownConvertHelper.Engine,
                MaxHeight = 460
            };
            viewer.Styles.Add(new StyleInclude(
                new Uri("avares://ClassIsland.Core/Themes/RichTextStyles.axaml")));

            await new FAContentDialog
            {
                Title = "MailIsland README",
                Content = new Border
                {
                    Child = viewer,
                    Padding = new Avalonia.Thickness(20, 0, 20, 0),
                    MinWidth = 620,
                    MaxHeight = 480
                },
                CloseButtonText = "关闭",
                DefaultButton = FAContentDialogButton.Close
            }.ShowAsync(topLevel);
        }
        catch (Exception ex)
        {
            this.ShowToast(new ToastMessage($"读取 README 失败：{ex.Message}")
            {
                Severity = FAInfoBarSeverity.Error
            });
        }
    }

    private void OnRestartClick(object? sender, RoutedEventArgs e) => RequestRestart();

    private void OnPageSettingsSaved(object? sender, bool success)
    {
        this.ShowToast(new ToastMessage(success
            ? "页面注册已保存，重启 ClassIsland 后生效。"
            : "页面注册保存失败，请检查配置文件权限或磁盘空间。")
        {
            Severity = success ? FAInfoBarSeverity.Success : FAInfoBarSeverity.Error
        });
    }

    private static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        IAppHost.TryGetService<IUriNavigationService>()?.NavigateWrapped(new Uri(url));
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MailIsland/1.0");
        return client;
    }
}
