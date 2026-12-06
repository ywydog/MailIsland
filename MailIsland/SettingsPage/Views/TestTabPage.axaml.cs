using System.Diagnostics;
using System.Drawing.Imaging;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Models.UI;
using ClassIsland.Shared;
using FluentAvalonia.UI.Controls;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Commands;
using MailIsland.Logic.Config;
using MailIsland.Logic.Contacts;
using MailIsland.Logic.Mail;
using MailIsland.Models;
using MailIsland.Models.Commands;
using MailIsland.Services;
using MailIsland.Services.Capture;
using MailIsland.Services.Commands;
using MailIsland.Shared;

namespace MailIsland.SettingsPage.Views;

/// <summary>测试页：在调试分类下对各功能做快速自检。</summary>
[SettingsPageInfo("mailisland.debug", "MailIsland 测试", FluentIcons.BeakerRegular, FluentIcons.BeakerRegular,
    SettingsPageCategory.Debug)]
public partial class TestTabPage : SettingsPageBase
{
    private readonly MailIslandConfigHandler _config;
    private readonly ISmtpClientService _smtp;
    private readonly IMailClientService _mail;
    private readonly MailNotificationProvider _notificationProvider;
    private readonly MailPollingService _polling;
    private readonly CommandLibraryStore _commandStore;
    private readonly IActionService _actionService;

    private bool _busy;

    public TestTabPage()
    {
        InitializeComponent();

        _config = IAppHost.GetService<MailIslandConfigHandler>();
        _smtp = IAppHost.GetService<ISmtpClientService>();
        _mail = IAppHost.GetService<IMailClientService>();
        _notificationProvider = IAppHost.GetService<MailNotificationProvider>();
        _polling = IAppHost.GetService<MailPollingService>();
        _commandStore = IAppHost.GetService<CommandLibraryStore>();
        _actionService = IAppHost.GetService<IActionService>();
        _commandStore.Load();

        StatusText.Text = "尚未执行测试。";
    }

    private async void OnTestSmtpClick(object? sender, RoutedEventArgs e)
    {
        await RunAsync("正在测试发信连接…", async (account, password, ct) =>
        {
            await _smtp.VerifyConnectionAsync(account, password, ct);
            return $"发信连接正常：{account.Email}";
        });
    }

    private async void OnTestImapClick(object? sender, RoutedEventArgs e)
    {
        await RunAsync("正在测试收信连接…", async (account, password, ct) =>
        {
            await _mail.VerifyConnectionAsync(account, password, ct);
            var mails = await _mail.FetchRecentAsync(account, password, 1, false, ct);
            return mails.Count > 0
                ? $"收信连接正常，最近一封：{mails[0].SubjectDisplay}"
                : "收信连接正常，收件箱暂无邮件。";
        });
    }

    private async void OnCaptureScreenClick(object? sender, RoutedEventArgs e)
    {
        await RunLocalAsync("正在获取屏幕截图…", () =>
        {
            using var bitmap = ScreenCapture.Capture();
            var path = BuildDesktopPath("screenshot", ".png");
            bitmap.Save(path, ImageFormat.Png);
            return Task.FromResult($"截图已保存到桌面：{Path.GetFileName(path)}（{bitmap.Width}×{bitmap.Height}）");
        });
    }

    private async void OnCaptureCameraClick(object? sender, RoutedEventArgs e)
    {
        await RunLocalAsync("正在获取摄像头画面…", async () =>
        {
            var photo = await CameraCapture.CapturePhotoAsync(null, CancellationToken.None);
            var path = BuildDesktopPath("camera", ".jpg");
            await File.WriteAllBytesAsync(path, photo.Bytes);
            return $"摄像头画面已保存到桌面：{Path.GetFileName(path)}（{photo.Width}×{photo.Height}）";
        });
    }

    private async void OnTestNotificationClick(object? sender, RoutedEventArgs e)
    {
        await RunAsync("正在推送示例提醒…", (account, _, _) =>
        {
            _notificationProvider.Notify(
                new MailMessage
                {
                    SenderName = "MailIsland",
                    SenderEmail = account.Email,
                    Subject = "这是一条测试提醒",
                    Date = DateTimeOffset.Now,
                    TextBody = "来自 MailIsland 测试页的示例提醒，用于检查提醒显示效果。",
                },
                account,
                _config.Data,
                keywordHit: false);

            return Task.FromResult(_config.Data.NotifyEnabled
                ? "已推送示例提醒。"
                : "已推送示例提醒，但“启用提醒”当前是关闭状态。");
        });
    }

    private async void OnTestSyncClick(object? sender, RoutedEventArgs e)
    {
        if (_polling.IsSyncing)
        {
            Report("正在同步中，请稍后再试。", FAInfoBarSeverity.Warning);
            return;
        }

        await RunAsync("正在同步收件箱…", async (_, _, ct) =>
        {
            await _polling.SyncOnceAsync(ct);
            return _polling.LastSyncTime is { } time
                ? $"同步完成，上次同步时间：{time.ToLocalTime():HH:mm:ss}"
                : "同步完成。";
        });
    }

    private void OnCheckGroupsClick(object? sender, RoutedEventArgs e)
    {
        var groups = _config.Data.ContactGroups;
        var members = groups.SelectMany(group => group.Members).ToList();
        var invalid = members.Count(member => !EmailAddressValidator.IsValid(member.Email));
        var lines = new List<string>
        {
            $"通讯组：{groups.Count} 个",
            $"收件人：{members.Count} 位",
            $"邮箱格式不正确：{invalid} 位"
        };

        if (groups.Count == 0)
        {
            lines.Add("尚未创建通讯组。");
        }
        else
        {
            lines.AddRange(groups.Select(group =>
                $"· {(!string.IsNullOrWhiteSpace(group.Name) ? group.Name : "未命名通讯组")}：{group.Members.Count} 位"));
        }

        ReportDetail(string.Join("\n", lines));
    }

    private void OnCheckCommandsClick(object? sender, RoutedEventArgs e)
    {
        _commandStore.Load();
        var commands = _commandStore.Commands;
        var groupIds = _config.Data.ContactGroups.Select(group => group.Id).ToHashSet(StringComparer.Ordinal);
        var missingGroupRefs = commands.Sum(command =>
            command.GroupIds.Count(id => !groupIds.Contains(id)));

        var lines = new List<string>
        {
            $"指令：{commands.Count} 条",
            $"已启用：{commands.Count(command => command.Enabled)} 条",
            $"行动合计：{commands.Sum(command => command.Actions.ActionItems.Count)} 个",
            $"未填写主题：{commands.Count(command => string.IsNullOrWhiteSpace(command.Subject))} 条",
            $"未配置行动：{commands.Count(command => command.Actions.ActionItems.Count == 0)} 条",
            $"引用已删除通讯组：{missingGroupRefs} 处"
        };

        if (commands.Count == 0)
        {
            lines.Add("尚未创建指令。");
        }
        else
        {
            lines.AddRange(commands.Take(20).Select(command =>
                $"· {(!string.IsNullOrWhiteSpace(command.Name) ? command.Name : "未命名指令")}" +
                $"：{(command.Enabled ? "已启用" : "已停用")}，主题“{(string.IsNullOrWhiteSpace(command.Subject) ? "(空)" : command.Subject)}”，" +
                $"行动 {command.Actions.ActionItems.Count} 个，通讯组 {command.GroupIds.Count} 个"));
            if (commands.Count > 20)
            {
                lines.Add($"……其余 {commands.Count - 20} 条未显示。");
            }
        }

        ReportDetail(string.Join("\n", lines));
    }

    private void OnCheckNotifyGroupsClick(object? sender, RoutedEventArgs e)
    {
        var groupIds = _config.Data.NotifyContactGroupIds;
        var resolved = ContactGroupResolver.Resolve(groupIds, _config.Data.ContactGroups);
        var lines = new List<string>
        {
            $"通讯组提醒：{(_config.Data.NotifyGroupFilterEnabled ? "已启用" : "已关闭")}",
            $"已选通讯组：{groupIds.Count} 个",
            $"有效收件人：{resolved.Members.Count} 位",
            $"缺失通讯组：{resolved.MissingGroupIds.Count} 个",
            $"无效邮箱：{resolved.InvalidMembers.Count} 位"
        };

        if (groupIds.Count == 0)
        {
            lines.Add("未选择通讯组；启用时不会过滤提醒。");
        }

        if (_config.Data.NotifyGroupFilterEnabled &&
            groupIds.Count > 0 &&
            resolved.Members.Count == 0)
        {
            lines.Add("当前条件下不会推送任何新邮件提醒。");
        }

        ReportDetail(string.Join("\n", lines));
    }

    private void OnOpenConfigFolderClick(object? sender, RoutedEventArgs e)
    {
        var folder = GlobalConstants.PluginConfigFolder;
        if (string.IsNullOrWhiteSpace(folder))
        {
            Report("插件配置目录不可用。", FAInfoBarSeverity.Warning);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
            Report("已打开插件配置文件夹。", FAInfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Report($"打开文件夹失败：{ex.Message}", FAInfoBarSeverity.Error);
        }
    }

    private async void OnCheckCommandMatchClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var subjectBox = new TextBox
        {
            PlaceholderText = "输入邮件主题",
            MinWidth = 320
        };
        var dialog = new FAContentDialog
        {
            Title = "检查指令匹配",
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock
                    {
                        Text = "输入一封邮件的主题，检查会命中哪些启用指令。",
                        TextWrapping = TextWrapping.Wrap
                    },
                    subjectBox
                }
            },
            PrimaryButtonText = "检查",
            CloseButtonText = "取消",
            DefaultButton = FAContentDialogButton.Primary
        };

        if (await dialog.ShowAsync(topLevel) != FAContentDialogResult.Primary)
        {
            return;
        }

        var subject = (subjectBox.Text ?? "").Trim();
        if (subject.Length == 0)
        {
            Report("请输入邮件主题。", FAInfoBarSeverity.Warning);
            return;
        }

        _commandStore.Load();
        var matches = _commandStore.Commands
            .Where(command => command.Enabled &&
                              CommandMatcher.Matches(subject, command.Subject, command.MatchMode))
            .ToList();

        if (matches.Count == 0)
        {
            ReportDetail($"主题“{subject}”未命中任何启用指令。");
            return;
        }

        var lines = new List<string>
        {
            $"主题“{subject}”命中 {matches.Count} 条启用指令（按执行顺序）："
        };
        lines.AddRange(matches.Select((command, index) =>
            $"{index + 1}. {(!string.IsNullOrWhiteSpace(command.Name) ? command.Name : "未命名指令")}" +
            $"（{(command.MatchMode == CommandMatchMode.Exact ? "完全匹配" : "包含匹配")}）"));
        ReportDetail(string.Join("\n", lines));
    }

    private async void OnRunTestCommandClick(object? sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        _commandStore.Load();
        var choices = _commandStore.Commands
            .Select(command => new CommandChoice(
                command,
                $"{(!string.IsNullOrWhiteSpace(command.Name) ? command.Name : "未命名指令")}" +
                $"{(command.Enabled ? "" : "（已停用）")}"))
            .ToList();

        if (choices.Count == 0)
        {
            Report("指令库中还没有指令。", FAInfoBarSeverity.Warning);
            return;
        }

        var combo = new ComboBox
        {
            ItemsSource = choices,
            SelectedIndex = 0,
            MinWidth = 320
        };
        var dialog = new FAContentDialog
        {
            Title = "执行指令测试",
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock
                    {
                        Text = "执行后会真的运行该指令的全部行动，可能发送邮件或截图。",
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = Brushes.Gray
                    },
                    combo
                }
            },
            PrimaryButtonText = "执行",
            CloseButtonText = "取消",
            DefaultButton = FAContentDialogButton.Close
        };

        if (await dialog.ShowAsync(topLevel) != FAContentDialogResult.Primary)
        {
            return;
        }

        if (combo.SelectedItem is not CommandChoice choice)
        {
            return;
        }

        var command = choice.Command;
        if (command.Actions.IsWorking)
        {
            Report("该指令的行动正在执行中，请稍后再试。", FAInfoBarSeverity.Warning);
            return;
        }

        if (command.Actions.ActionItems.Count == 0)
        {
            Report($"指令“{command.Name}”没有配置行动。", FAInfoBarSeverity.Warning);
            return;
        }

        await RunLocalAsync($"正在执行指令“{command.Name}”…", async () =>
        {
            var groups = ContactGroupResolver.Resolve(command.GroupIds, _config.Data.ContactGroups);
            using var scope = CommandExecutionContext.Begin(groups.Members);
            await _actionService.InvokeActionSetAsync(command.Actions, isRevertable: false);

            var enabledText = command.Enabled ? "" : "（该指令当前已停用）";
            var issueText = groups.MissingGroupIds.Count > 0 || groups.InvalidMembers.Count > 0
                ? $"，缺失通讯组 {groups.MissingGroupIds.Count} 个，无效邮箱 {groups.InvalidMembers.Count} 个"
                : "";
            return $"指令“{command.Name}”已执行，通讯组收件人 {groups.Members.Count} 位{issueText}{enabledText}。";
        });
    }

    private async void ReportDetail(string detail)
    {
        StatusText.Text = $"{DateTime.Now:HH:mm:ss}\n{detail}";

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        try
        {
            await new FAContentDialog
            {
                Title = "调试信息",
                Content = new ScrollViewer
                {
                    Content = new TextBlock
                    {
                        Text = detail,
                        TextWrapping = TextWrapping.Wrap
                    },
                    MaxHeight = 420,
                    MinWidth = 420
                },
                CloseButtonText = "关闭",
                DefaultButton = FAContentDialogButton.Close
            }.ShowAsync(topLevel);
        }
        catch
        {
            // 对话框无法显示时，至少保留底部状态文本。
        }
    }

    /// <summary>统一处理账号解析、忙碌状态与结果提示。</summary>
    private async Task RunAsync(
        string startedMessage,
        Func<MailAccountSettings, string, CancellationToken, Task<string>> action)
    {
        if (_busy) return;

        var account = ResolveAccount();
        if (account == null)
        {
            Report("没有可用的邮箱账号，请先在“账号”页添加并填写授权码。", FAInfoBarSeverity.Warning);
            return;
        }

        _busy = true;
        StatusText.Text = startedMessage;
        try
        {
            var password = _config.Protector.Decrypt(account.EncryptedPassword);
            var message = await action(account, password, CancellationToken.None);
            Report(message, FAInfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Report($"操作失败：{ex.Message}", FAInfoBarSeverity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>执行不需要邮箱账号的本地测试。</summary>
    private async Task RunLocalAsync(string startedMessage, Func<Task<string>> action)
    {
        if (_busy) return;

        _busy = true;
        StatusText.Text = startedMessage;
        try
        {
            Report(await action(), FAInfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Report($"操作失败：{ex.Message}", FAInfoBarSeverity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private static string BuildDesktopPath(string prefix, string extension)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(desktop))
        {
            throw new InvalidOperationException("找不到桌面目录。");
        }

        return Path.Combine(desktop, $"{prefix}-{DateTime.Now:yyyyMMdd-HHmmss-fff}{extension}");
    }

    private sealed class CommandChoice
    {
        public CommandChoice(CommandRule command, string label)
        {
            Command = command;
            Label = label;
        }

        public CommandRule Command { get; }

        public string Label { get; }

        public override string ToString() => Label;
    }

    private MailAccountSettings? ResolveAccount() => _config.Data.Accounts
        .FirstOrDefault(account => account.Enabled &&
                                   !string.IsNullOrWhiteSpace(account.Email) &&
                                   !string.IsNullOrWhiteSpace(account.EncryptedPassword));

    private void Report(string message, FAInfoBarSeverity severity)
    {
        StatusText.Text = $"{DateTime.Now:HH:mm:ss}  {message}";
        this.ShowToast(new ToastMessage(message)
        {
            Severity = severity,
            Duration = TimeSpan.FromSeconds(8),
        });
    }
}
