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
using ClassIsland.Shared.Enums;
using FluentAvalonia.UI.Controls;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Commands;
using MailIsland.Logic.Config;
using MailIsland.Logic.Contacts;
using MailIsland.Logic.Keyword;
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
    private readonly ILessonsService _lessons;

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
        _lessons = IAppHost.GetService<ILessonsService>();
        _commandStore.Load();
        ContactsAndCommandsDebugSection.IsVisible = _config.Data.SettingsPages.ContactGroupsPage;
        Loaded += (_, _) =>
        {
            ContactsAndCommandsDebugSection.IsVisible = _config.Data.SettingsPages.ContactGroupsPage;
        };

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

    private async void OnSimulateReceiveClick(object? sender, RoutedEventArgs e)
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

        var senderEmailBox = new TextBox
        {
            PlaceholderText = "例如 teacher@example.com",
            MinWidth = 360
        };
        var senderNameBox = new TextBox
        {
            PlaceholderText = "例如 王老师（可留空）",
            MinWidth = 360
        };
        var subjectBox = new TextBox
        {
            PlaceholderText = "邮件主题",
            MinWidth = 360
        };
        var bodyBox = new TextBox
        {
            PlaceholderText = "邮件正文（可留空）",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 120
        };

        var dialog = new FAContentDialog
        {
            Title = "接收验证",
            Content = new ScrollViewer
            {
                MaxHeight = 520,
                Content = new StackPanel
                {
                    Spacing = 8,
                    MinWidth = 420,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = "“验证”只检查规则；“作为新邮件投递”会把邮件送入本地收信链路，" +
                                   "按当前设置推送提醒并执行命中的指令，可能发送邮件或截图。" +
                                   "投递不会访问邮箱服务器，离线可用。",
                            TextWrapping = TextWrapping.Wrap,
                            Foreground = Brushes.Gray
                        },
                        new TextBlock { Text = "发件地址" },
                        senderEmailBox,
                        new TextBlock { Text = "发件名称（可选）" },
                        senderNameBox,
                        new TextBlock { Text = "邮件主题" },
                        subjectBox,
                        new TextBlock { Text = "正文（可选）" },
                        bodyBox
                    }
                }
            },
            PrimaryButtonText = "验证",
            SecondaryButtonText = "作为新邮件投递",
            CloseButtonText = "取消",
            DefaultButton = FAContentDialogButton.Primary
        };

        var result = await dialog.ShowAsync(topLevel);
        if (result is not (FAContentDialogResult.Primary or FAContentDialogResult.Secondary))
        {
            return;
        }

        var senderEmail = (senderEmailBox.Text ?? "").Trim();
        if (!EmailAddressValidator.IsValid(senderEmail))
        {
            Report("发件地址格式不正确，请填写完整的邮箱地址。", FAInfoBarSeverity.Warning);
            return;
        }

        var mail = new MailMessage
        {
            SenderEmail = senderEmail,
            SenderName = (senderNameBox.Text ?? "").Trim(),
            Subject = (subjectBox.Text ?? "").Trim(),
            TextBody = bodyBox.Text ?? "",
            Date = DateTimeOffset.Now
        };

        var account = ResolveSimulationAccount();
        if (result == FAContentDialogResult.Secondary)
        {
            _polling.SimulateIncomingMail(mail, account);

            var lines = new List<string>
            {
                "投递结果：模拟邮件已作为新邮件送入本地收信链路。",
                "· 未访问邮箱服务器，离线可用。",
                "· 提醒与指令按下方检查结果处理；命中的指令行动会在后台执行。",
                ""
            };
            if (account is null)
            {
                lines.Add("注意：没有可用账号，本次只会触发新邮件自动化与指令，不会推送提醒。");
                lines.Add("");
            }

            lines.Add(BuildReceiveReport(mail, account));
            ReportDetail(string.Join("\n", lines), "接收验证结果");
            return;
        }

        ReportDetail(BuildReceiveReport(mail, account), "接收验证结果");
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
            var groups = _config.Data.SettingsPages.ContactGroupsPage
                ? ContactGroupResolver.Resolve(command.GroupIds, _config.Data.ContactGroups)
                : new ContactGroupResolution();
            using var scope = CommandExecutionContext.Begin(groups.Members);
            await _actionService.InvokeActionSetAsync(command.Actions, isRevertable: false);

            var enabledText = command.Enabled ? "" : "（该指令当前已停用）";
            var issueText = groups.MissingGroupIds.Count > 0 || groups.InvalidMembers.Count > 0
                ? $"，缺失通讯组 {groups.MissingGroupIds.Count} 个，无效邮箱 {groups.InvalidMembers.Count} 个"
                : "";
            return $"指令“{command.Name}”已执行，通讯组收件人 {groups.Members.Count} 位{issueText}{enabledText}。";
        });
    }

    /// <summary>按收信、指令、通讯组三段生成模拟接收报告，不产生实际动作。</summary>
    private string BuildReceiveReport(MailMessage mail, MailAccountSettings? account)
    {
        _commandStore.Load();
        var data = _config.Data;
        var lines = new List<string>
        {
            $"模拟邮件：{mail.SenderDisplay} <{mail.SenderEmail}>",
            $"主题：{mail.SubjectDisplay}",
            ""
        };

        var notifyProblems = new List<string>();
        var groupFilterActive = data.SettingsPages.ContactGroupsPage &&
                                data.NotifyGroupFilterEnabled &&
                                data.NotifyContactGroupIds.Count > 0;
        var notifyGroups = ContactGroupResolver.Resolve(data.NotifyContactGroupIds, data.ContactGroups);
        var senderInNotifyGroup = notifyGroups.Members.Any(member =>
            string.Equals(member.Email, mail.SenderEmail, StringComparison.OrdinalIgnoreCase));

        lines.Add("【收信链路】");
        if (account is null)
        {
            lines.Add("· 没有可用账号，无法推送提醒；仍会触发新邮件自动化与指令。");
            notifyProblems.Add("没有可用账号");
        }
        else
        {
            lines.Add($"· 模拟收件账号：{DescribeAccount(account)}");
            var accountIssues = GetAccountIssues(account);
            if (accountIssues.Count > 0)
            {
                lines.Add($"· 真实收信前置条件：{string.Join("、", accountIssues)}" +
                          "（仅影响真实同步，不影响本地投递）");
            }

            if (!data.NotifyEnabled) notifyProblems.Add("全局提醒已关闭");
            if (!account.NotifyEnabled) notifyProblems.Add("账号提醒已关闭");

            lines.Add($"· 全局提醒：{OnOff(data.NotifyEnabled)}；账号提醒：{OnOff(account.NotifyEnabled)}");
            lines.Add($"· 免打扰：{DescribeQuietHours()}");

            if (groupFilterActive)
            {
                var selectedCount = data.NotifyContactGroupIds
                    .Distinct(StringComparer.Ordinal)
                    .Count();
                lines.Add($"· 通讯组提醒：已启用，已选 {selectedCount} 个组，" +
                          $"有效收件人 {notifyGroups.Members.Count} 位；" +
                          $"发件人{(senderInNotifyGroup ? "在" : "不在")}所选通讯组内");
                if (!senderInNotifyGroup)
                {
                    notifyProblems.Add("发件人不在所选通讯组内");
                }
            }
            else if (data.NotifyGroupFilterEnabled)
            {
                lines.Add("· 通讯组提醒：已启用但未选择通讯组，不会过滤提醒。");
            }
            else
            {
                lines.Add("· 通讯组提醒：未启用。");
            }
        }

        var enabledRules = data.KeywordRules.Where(rule => rule.Enabled).ToList();
        if (enabledRules.Count == 0)
        {
            lines.Add("· 关键词：未启用规则，默认所有邮件都提醒。");
        }
        else
        {
            var candidate = new MailCandidate(mail.SenderName, mail.SenderEmail, mail.Subject, mail.TextBody);
            var matchedRule = enabledRules.FirstOrDefault(rule =>
                KeywordMatcher.Matches(candidate, new[] { rule }));
            if (matchedRule is null)
            {
                lines.Add($"· 关键词：未命中 {enabledRules.Count} 条启用规则。");
                notifyProblems.Add("未命中关键词规则");
            }
            else
            {
                lines.Add($"· 关键词：命中“{matchedRule.Keyword}”。");
            }
        }

        lines.Add(notifyProblems.Count == 0
            ? "结论：会推送一条新邮件提醒。"
            : $"结论：不会推送提醒（{string.Join("、", notifyProblems)}）。");
        lines.Add("");

        lines.Add("【指令库】");
        var matchedCommands = new List<CommandRule>();
        if (!_commandStore.Data.Enabled)
        {
            lines.Add("· 指令库总开关已关闭，不会执行任何指令。");
        }
        else if (string.IsNullOrWhiteSpace(mail.Subject))
        {
            lines.Add("· 邮件主题为空，指令不会触发。");
        }
        else if (IsOwnAccountEmail(mail.SenderEmail))
        {
            lines.Add("· 发件人是本插件已配置的账号，按防循环规则不会触发指令。");
        }
        else
        {
            matchedCommands = _commandStore.Commands
                .Where(command => command.Enabled &&
                                  CommandMatcher.Matches(mail.Subject, command.Subject, command.MatchMode))
                .ToList();

            if (matchedCommands.Count == 0)
            {
                lines.Add("· 未命中任何启用指令。");
            }
            else
            {
                lines.Add($"· 命中 {matchedCommands.Count} 条启用指令，将按列表顺序执行：");
                var groupNames = BuildGroupNameMap();
                for (var i = 0; i < matchedCommands.Count; i++)
                {
                    var command = matchedCommands[i];
                    var name = string.IsNullOrWhiteSpace(command.Name) ? "未命名指令" : command.Name;
                    var actionCount = command.Actions.ActionItems.Count;
                    lines.Add($"{i + 1}. {name}：" +
                              $"{(actionCount == 0 ? "不会执行（未配置行动）" : $"会执行 {actionCount} 个行动")}" +
                              $"（{(command.MatchMode == CommandMatchMode.Exact ? "完全匹配" : "包含匹配")}）");

                    if (command.GroupIds.Count == 0)
                    {
                        lines.Add("   通讯组：未使用");
                        continue;
                    }

                    if (!data.SettingsPages.ContactGroupsPage)
                    {
                        lines.Add("   通讯组：功能已关闭，执行时不会注入收件人");
                        continue;
                    }

                    var groups = ContactGroupResolver.Resolve(command.GroupIds, data.ContactGroups);
                    var names = command.GroupIds
                        .Distinct(StringComparer.Ordinal)
                        .Select(id => groupNames.TryGetValue(id, out var groupName)
                            ? groupName
                            : $"已删除的组（{id}）");
                    lines.Add($"   通讯组：{string.Join("、", names)}；有效收件人 {groups.Members.Count} 位");

                    if (groups.MissingGroupIds.Count > 0)
                    {
                        lines.Add($"   缺失通讯组 {groups.MissingGroupIds.Count} 个，执行时会被跳过。");
                    }

                    if (groups.InvalidMembers.Count > 0)
                    {
                        var invalid = string.Join("、", groups.InvalidMembers.Take(5));
                        var ellipsis = groups.InvalidMembers.Count > 5 ? "…" : "";
                        lines.Add($"   无效邮箱 {groups.InvalidMembers.Count} 位，执行时会被跳过：{invalid}{ellipsis}");
                    }
                }
            }
        }
        lines.Add("");

        lines.Add("【通讯组】");
        if (!data.SettingsPages.ContactGroupsPage)
        {
            lines.Add("· 通讯组功能已在页面注册中关闭，本次不使用通讯组。");
            return string.Join("\n", lines);
        }

        var allMembers = data.ContactGroups
            .SelectMany(group => group.Members ?? new List<ContactGroupMember>())
            .ToList();
        var allInvalid = allMembers.Count(member =>
            !EmailAddressValidator.IsValid((member.Email ?? "").Trim()));
        lines.Add($"· 通讯组库：{data.ContactGroups.Count} 个组，{allMembers.Count} 位成员，无效邮箱 {allInvalid} 位");

        var usedGroupIds = new List<string>();
        if (groupFilterActive)
        {
            usedGroupIds.AddRange(data.NotifyContactGroupIds);
        }

        foreach (var command in matchedCommands.Where(command => command.Actions.ActionItems.Count > 0))
        {
            usedGroupIds.AddRange(command.GroupIds);
        }

        var usedIds = usedGroupIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (usedIds.Count == 0)
        {
            lines.Add("· 本次邮件未使用通讯组。");
        }
        else
        {
            var used = ContactGroupResolver.Resolve(usedIds, data.ContactGroups);
            lines.Add($"· 本次涉及 {usedIds.Count} 个组：有效收件人 {used.Members.Count} 位（去重），" +
                      $"缺失组 {used.MissingGroupIds.Count} 个，无效邮箱 {used.InvalidMembers.Count} 位");
        }

        return string.Join("\n", lines);
    }

    /// <summary>优先选择能真实收信的账号，找不到时退回已配置的账号用于展示。</summary>
    private MailAccountSettings? ResolveSimulationAccount() => _config.Data.Accounts
        .FirstOrDefault(account => account.IsSelected &&
                                   account.Enabled &&
                                   !string.IsNullOrWhiteSpace(account.Email) &&
                                   !string.IsNullOrWhiteSpace(account.ImapServer) &&
                                   !string.IsNullOrWhiteSpace(account.EncryptedPassword))
        ?? _config.Data.Accounts.FirstOrDefault(account => account.Enabled &&
                                                           !string.IsNullOrWhiteSpace(account.Email) &&
                                                           !string.IsNullOrWhiteSpace(account.ImapServer) &&
                                                           !string.IsNullOrWhiteSpace(account.EncryptedPassword))
        ?? _config.Data.Accounts.FirstOrDefault(account => account.IsSelected &&
                                                           !string.IsNullOrWhiteSpace(account.Email))
        ?? _config.Data.Accounts.FirstOrDefault(account => !string.IsNullOrWhiteSpace(account.Email));

    private static string DescribeAccount(MailAccountSettings account)
    {
        var name = string.IsNullOrWhiteSpace(account.DisplayName) ? "未命名账号" : account.DisplayName.Trim();
        var issues = GetAccountIssues(account);

        return issues.Count == 0
            ? $"{name} <{account.Email}>"
            : $"{name} <{account.Email}>（{string.Join("、", issues)}）";
    }

    private static List<string> GetAccountIssues(MailAccountSettings account)
    {
        var issues = new List<string>();
        if (!account.Enabled) issues.Add("账号未启用");
        if (string.IsNullOrWhiteSpace(account.ImapServer)) issues.Add("未填写 IMAP 服务器");
        if (string.IsNullOrWhiteSpace(account.EncryptedPassword)) issues.Add("未填写授权码");
        return issues;
    }

    private string DescribeQuietHours()
    {
        var data = _config.Data;
        if (!data.QuietHoursEnabled)
        {
            return "未启用";
        }

        if (QuietHours.IsQuietTime(DateTime.Now, data.QuietHoursPeriods))
        {
            return "已启用，当前处于免打扰时段";
        }

        if (data.QuietDuringClass && _lessons.CurrentState == TimeState.OnClass)
        {
            return "已启用，当前正在上课";
        }

        return "已启用，当前不在免打扰时段";
    }

    private bool IsOwnAccountEmail(string senderEmail) => _config.Data.Accounts.Any(account =>
        !string.IsNullOrWhiteSpace(account.Email) &&
        string.Equals(account.Email.Trim(), senderEmail, StringComparison.OrdinalIgnoreCase));

    private Dictionary<string, string> BuildGroupNameMap()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in _config.Data.ContactGroups)
        {
            if (string.IsNullOrWhiteSpace(group.Id))
            {
                continue;
            }

            result[group.Id] = string.IsNullOrWhiteSpace(group.Name) ? "未命名通讯组" : group.Name;
        }

        return result;
    }

    private static string OnOff(bool value) => value ? "已开启" : "已关闭";

    private async void ReportDetail(string detail, string title = "调试信息")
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
                Title = title,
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
