using MailIsland.Logic.Config;
using MailIsland.Models;
using MimeKit;

namespace MailIsland.Services;

public interface IMailClientService
{
    /// <summary>校验账号连接（IMAP + 认证）。</summary>
    Task VerifyConnectionAsync(MailAccountSettings account, string plainPassword, CancellationToken ct);

    /// <summary>拉取最近 count 封邮件；<paramref name="includeBodies"/> 为 false 时只取摘要。</summary>
    Task<List<MailMessage>> FetchRecentAsync(
        MailAccountSettings account, string plainPassword, int count, bool includeBodies, CancellationToken ct);

    /// <summary>拉取“已发送”文件夹中的最近邮件；<paramref name="includeBodies"/> 为 false 时只取摘要。</summary>
    Task<List<MailMessage>> FetchSentAsync(
        MailAccountSettings account, string plainPassword, int count, CancellationToken ct,
        bool includeBodies = true);

    /// <summary>为已拉取的邮件补充正文（仅对需要推送的新邮件调用，避免每轮全量下载）。</summary>
    Task FillBodiesAsync(
        MailAccountSettings account, string plainPassword, IReadOnlyList<MailMessage> mails, CancellationToken ct);

    /// <summary>下载指定邮件的单个附件；<paramref name="progress"/> 以 0–100 报告进度。</summary>
    Task<byte[]> DownloadAttachmentAsync(
        MailAccountSettings account, string plainPassword, uint uid, string partSpecifier,
        CancellationToken ct, IProgress<double>? progress = null);

    /// <summary>把邮件标记为已读（服务器端 \Seen）。</summary>
    Task MarkAsReadAsync(
        MailAccountSettings account, string plainPassword, uint uid, CancellationToken ct);

    /// <summary>把已发送邮件追加到“已发送”文件夹。</summary>
    Task AppendToSentAsync(
        MailAccountSettings account, string plainPassword, MimeMessage message, CancellationToken ct);
}
