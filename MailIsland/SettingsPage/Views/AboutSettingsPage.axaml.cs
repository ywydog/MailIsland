using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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
[Group(GlobalConstants.SettingsGroupId)]
[HidePageTitle]
[SettingsPageInfo("mailisland.settings.about", "关于", FluentIcons.InfoRegular, FluentIcons.InfoRegular)]
public partial class AboutSettingsPage : SettingsPageBase
{
    private const string BannerAssetUri = "avares://MailIsland/Assets/banner.png";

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

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        LoadBanner();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        BannerImage.Source = null;
        BannerFallback.IsVisible = true;
        _banner?.Dispose();
        _banner = null;
    }

    private void OnManagePagesClick(object? sender, RoutedEventArgs e) => ViewModel.OpenPageDrawer();

    private void OnClosePageDrawerClick(object? sender, RoutedEventArgs e) => ViewModel.ClosePageDrawer();

    private void OnApplyPageDrawerClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.ApplyPageSettings();
        RequestRestart();
    }

    private void LoadBanner()
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri(BannerAssetUri));
            var bitmap = new Bitmap(stream);
            _banner?.Dispose();
            _banner = bitmap;
            BannerImage.Source = bitmap;
            BannerFallback.IsVisible = false;
        }
        catch
        {
            // 内嵌资源缺失时退回渐变文字头图
            BannerImage.Source = null;
            BannerFallback.IsVisible = true;
        }

        BannerPanel.IsVisible = true;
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

    private static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        IAppHost.TryGetService<IUriNavigationService>()?.NavigateWrapped(new Uri(url));
    }
}
