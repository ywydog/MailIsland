using System.Text.RegularExpressions;

namespace MailIsland.Logic.Mail;

/// <summary>邮箱地址格式校验。</summary>
public static class EmailAddressValidator
{
    private static readonly Regex EmailRegex = new(
        @"^[^@\s<>]+@[^@\s<>]+\.[^@\s<>]+$",
        RegexOptions.Compiled);

    /// <summary>判断一个字符串是否是格式正确的邮箱地址。</summary>
    public static bool IsValid(string? address) =>
        !string.IsNullOrWhiteSpace(address) && EmailRegex.IsMatch(address.Trim());
}
