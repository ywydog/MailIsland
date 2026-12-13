using System.Threading.Channels;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Commands;
using MailIsland.Logic.Contacts;
using MailIsland.Models;
using MailIsland.Models.Commands;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MailIsland.Services.Commands;

/// <summary>
/// 指令库执行服务：新邮件到达后按列表顺序找出所有匹配的指令，
/// 再一条一条执行它们的行动。
/// </summary>
public sealed class CommandRuleService : IHostedService, IDisposable
{
    private readonly MailPollingService _polling;
    private readonly MailIslandConfigHandler _config;
    private readonly CommandLibraryStore _commandStore;
    private readonly IActionService _actionService;
    private readonly ILogger<CommandRuleService> _logger;

    private readonly Channel<CommandExecutionRequest> _queue =
        Channel.CreateUnbounded<CommandExecutionRequest>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true
        });

    private CancellationTokenSource? _cts;
    private Task? _consumerTask;
    private bool _subscribed;

    public CommandRuleService(
        MailPollingService polling,
        MailIslandConfigHandler config,
        CommandLibraryStore commandStore,
        IActionService actionService,
        ILogger<CommandRuleService> logger)
    {
        _polling = polling;
        _config = config;
        _commandStore = commandStore;
        _actionService = actionService;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_subscribed)
        {
            return Task.CompletedTask;
        }

        _cts = new CancellationTokenSource();
        _polling.NewMailReceived += OnNewMailReceived;
        _subscribed = true;
        _consumerTask = Task.Run(() => ConsumeAsync(_cts.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_subscribed)
        {
            _polling.NewMailReceived -= OnNewMailReceived;
            _subscribed = false;
        }

        _queue.Writer.TryComplete();
        _cts?.Cancel();

        if (_consumerTask is not null)
        {
            try
            {
                await _consumerTask.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
            {
                // 退出时不再等待未完成的行动。
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "指令执行服务退出时出现异常");
            }
        }

        _cts?.Dispose();
        _cts = null;
    }

    private void OnNewMailReceived(object? sender, MailMessage mail)
    {
        try
        {
            if (!_commandStore.Data.Enabled)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(mail.Subject))
            {
                return;
            }

            if (IsSentByOwnAccount(mail.SenderEmail))
            {
                _logger.LogDebug("忽略自己账号发出的邮件，避免指令被自己的邮件反复触发");
                return;
            }

            var matched = _commandStore.Commands
                .Where(command => command.Enabled &&
                                  CommandMatcher.Matches(mail.Subject, command.Subject, command.MatchMode))
                .ToList();

            if (matched.Count == 0)
            {
                return;
            }

            _logger.LogInformation("新邮件命中 {Count} 条指令", matched.Count);
            foreach (var command in matched)
            {
                _queue.Writer.TryWrite(new CommandExecutionRequest(command));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "检查新邮件指令时发生错误");
        }
    }

    private async Task ConsumeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var request in _queue.Reader.ReadAllAsync(cancellationToken))
            {
                await ExecuteAsync(request, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // 正常退出。
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "指令执行队列异常退出");
        }
    }

    private async Task ExecuteAsync(CommandExecutionRequest request, CancellationToken cancellationToken)
    {
        var command = request.Command;
        try
        {
            if (!_commandStore.Data.Enabled ||
                !_commandStore.Commands.Contains(command) ||
                !command.Enabled)
            {
                return;
            }

            if (command.Actions.ActionItems.Count == 0)
            {
                _logger.LogWarning("指令“{Name}”没有设置行动，已跳过", command.Name);
                return;
            }

            var groups = _config.Data.SettingsPages.ContactGroupsPage
                ? ContactGroupResolver.Resolve(command.GroupIds, _config.Data.ContactGroups)
                : new ContactGroupResolution();
            if (groups.MissingGroupIds.Count > 0)
            {
                _logger.LogWarning("指令“{Name}”引用的通讯组已不存在：{Ids}",
                    command.Name, string.Join("、", groups.MissingGroupIds));
            }

            if (groups.InvalidMembers.Count > 0)
            {
                _logger.LogWarning("指令“{Name}”的通讯组里有 {Count} 个邮箱格式不对，已跳过",
                    command.Name, groups.InvalidMembers.Count);
            }

            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                using var scope = CommandExecutionContext.Begin(groups.Members);
                await _actionService.InvokeActionSetAsync(command.Actions, isRevertable: false);
            });

            _logger.LogInformation("指令“{Name}”执行完成", command.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "执行指令“{Name}”失败", command.Name);
        }
    }

    private bool IsSentByOwnAccount(string? senderEmail)
    {
        var sender = (senderEmail ?? "").Trim();
        if (sender.Length == 0)
        {
            return false;
        }

        return _config.Data.Accounts.Any(account =>
            !string.IsNullOrWhiteSpace(account.Email) &&
            string.Equals(account.Email.Trim(), sender, StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        _cts?.Dispose();
    }

    private sealed record CommandExecutionRequest(CommandRule Command);
}
