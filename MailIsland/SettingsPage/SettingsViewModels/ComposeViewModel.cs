using CommunityToolkit.Mvvm.ComponentModel;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;
using MailIsland.Logic.Mail;
using MailIsland.Services;
using MimeKit;
using MimeKit.Utils;

namespace MailIsland.SettingsPage.SettingsViewModels;

/// <summary>写邮件页 ViewModel：邮件只包含主题与正文，校验并发送。</summary>
public partial class ComposeViewModel : ObservableObject
{
    private readonly MailAccountSettings _account;
    private readonly MailIslandConfigHandler _config;
    private readonly ISmtpClientService _smtp;
    private readonly IMailClientService _mail;

    [ObservableProperty] private string _to = "";
    [ObservableProperty] private string _subject = "";
    [ObservableProperty] private string _body = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _isSending;
    [ObservableProperty] private bool _saveSentCopy;

    public ComposeViewModel(
        MailAccountSettings account,
        MailIslandConfigHandler config,
        ISmtpClientService smtp,
        IMailClientService mail)
    {
        _account = account;
        _config = config;
        _smtp = smtp;
        _mail = mail;
        _saveSentCopy = config.Data.SaveSentCopy;
    }

    /// <summary>是否已填写任何内容（用于返回时的放弃确认）。</summary>
    public bool HasContent =>
        !string.IsNullOrWhiteSpace(To) ||
        !string.IsNullOrWhiteSpace(Subject) ||
        !string.IsNullOrWhiteSpace(Body);

    /// <summary>回复/转发时预填内容；签名会自动附加在正文前。</summary>
    public void ApplyPrefill(string? to, string? subject, string? quote)
    {
        if (!string.IsNullOrWhiteSpace(to)) To = to;
        if (!string.IsNullOrWhiteSpace(subject)) Subject = subject;

        var parts = new List<string>();
        var signature = _account.Signature?.Trim();
        if (!string.IsNullOrWhiteSpace(signature)) parts.Add(signature);
        if (!string.IsNullOrWhiteSpace(quote)) parts.Add(quote.Trim());

        Body = string.Join("\n\n", parts);
    }

    /// <summary>发送邮件；成功返回 true（保存到已发送失败也视为发送成功）。</summary>
    public async Task<bool> SendAsync(CancellationToken ct = default)
    {
        var errors = Validate();
        if (errors.Count > 0)
        {
            Status = errors[0];
            return false;
        }

        if (string.IsNullOrWhiteSpace(_account.EncryptedPassword))
        {
            Status = "该账号尚未设置授权码。";
            return false;
        }

        IsSending = true;
        Status = "正在发送…";
        try
        {
            var plainPassword = _config.Protector.Decrypt(_account.EncryptedPassword);
            var message = BuildMessage();

            await _smtp.SendAsync(_account, plainPassword, message, ct);

            if (SaveSentCopy)
            {
                try
                {
                    await _mail.AppendToSentAsync(_account, plainPassword, message, ct);
                }
                catch
                {
                    Status = "已发送，但未能保存到“已发送”。";
                    return true;
                }
            }

            Status = "已发送";
            return true;
        }
        catch (OperationCanceledException)
        {
            Status = "已取消发送。";
            return false;
        }
        catch (Exception ex)
        {
            Status = ex.Message;
            return false;
        }
        finally
        {
            IsSending = false;
        }
    }

    private List<string> Validate()
    {
        var errors = new List<string>();

        var to = AddressListParser.Parse(To);
        if (to.Addresses.Count == 0) errors.Add("请填写至少一个有效的收件人。");
        if (to.HasInvalid) errors.Add($"收件人格式不正确：{string.Join("、", to.Invalid)}");

        return errors;
    }

    private MimeMessage BuildMessage()
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_account.DisplayName, _account.Email));

        AddAddresses(message.To, To);

        message.Subject = Subject.Trim();
        message.Date = DateTimeOffset.Now;
        message.MessageId = MimeUtils.GenerateMessageId();

        message.Body = new TextPart("plain") { Text = Body ?? "" };
        return message;
    }

    private static void AddAddresses(InternetAddressList target, string input)
    {
        foreach (var entry in AddressListParser.Parse(input).Addresses)
        {
            target.Add(new MailboxAddress(entry.Name, entry.Address));
        }
    }
}
