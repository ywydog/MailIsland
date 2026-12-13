using ClassIsland.Core.Abstractions.Automation;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Icons;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;
using MailIsland.Logic.Mail;
using MailIsland.Models.Automation;
using MailIsland.Services.Commands;
using MailIsland.Shared;
using Microsoft.Extensions.Logging;
using MimeKit;
using MimeKit.Utils;

namespace MailIsland.Services.Automation.Actions;

/// <summary>“发送邮件”自动化行动。</summary>
[ActionInfo(GlobalConstants.SendMailActionId, "发送邮件", FluentIcons.SendRegular, addDefaultToMenu: false)]
public class SendMailAction(
    ILogger<SendMailAction> logger,
    MailIslandConfigHandler config,
    ISmtpClientService smtp,
    IMailClientService mail) : ActionBase<SendMailActionSettings>
{
    protected override async Task OnInvoke()
    {
        await base.OnInvoke();

        var account = ResolveAccount()
                      ?? throw new InvalidOperationException("发送邮件：没有可用的邮箱账号，请先在“账号”页添加。");
        if (string.IsNullOrWhiteSpace(account.EncryptedPassword))
        {
            throw new InvalidOperationException("发送邮件：该账号尚未设置授权码。");
        }

        var recipients = CommandRecipientResolver.Resolve(
            Settings.To,
            Settings.UseCommandGroups && config.Data.SettingsPages.ContactGroupsPage);
        if (recipients.InvalidManual.Count > 0)
        {
            throw new InvalidOperationException(
                $"发送邮件：收件人格式不正确：{string.Join("、", recipients.InvalidManual)}");
        }

        if (recipients.InvalidGroupMembers.Count > 0)
        {
            logger.LogWarning("发送邮件：通讯组中有 {Count} 个邮箱格式不正确，已跳过。",
                recipients.InvalidGroupMembers.Count);
        }

        if (recipients.Addresses.Count == 0)
        {
            throw new InvalidOperationException("发送邮件：缺少收件人，请填写收件人或选择通讯组。");
        }

        var message = BuildMessage(account, recipients.Addresses);
        var plainPassword = config.Protector.Decrypt(account.EncryptedPassword);

        await smtp.SendAsync(account, plainPassword, message, InterruptCancellationToken);

        if (Settings.SaveSentCopy)
        {
            try
            {
                await mail.AppendToSentAsync(account, plainPassword, message, InterruptCancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "发送邮件：已发送，但保存到“已发送”失败");
            }
        }

        logger.LogInformation("自动化发送邮件完成");
    }

    private MailAccountSettings? ResolveAccount()
    {
        var accounts = config.Data.Accounts
            .Where(a => a.Enabled && !string.IsNullOrWhiteSpace(a.Email))
            .ToList();

        if (accounts.Count == 0) return null;

        if (!string.IsNullOrWhiteSpace(Settings.AccountId))
        {
            var match = accounts.FirstOrDefault(a => a.Id == Settings.AccountId);
            if (match != null) return match;
        }

        return accounts[0];
    }

    private MimeMessage BuildMessage(
        MailAccountSettings account,
        IReadOnlyList<AddressEntry> recipients)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(account.DisplayName, account.Email));

        foreach (var entry in recipients)
        {
            message.To.Add(new MailboxAddress(entry.Name, entry.Address));
        }

        message.Subject = Settings.Subject?.Trim() ?? "";
        message.Date = DateTimeOffset.Now;
        message.MessageId = MimeUtils.GenerateMessageId();

        var body = Settings.Body ?? "";
        var signature = account.Signature?.Trim();
        if (!string.IsNullOrWhiteSpace(signature))
        {
            body = string.IsNullOrWhiteSpace(body) ? signature : $"{body}\n\n{signature}";
        }

        message.Body = new TextPart("plain") { Text = body };
        return message;
    }
}
