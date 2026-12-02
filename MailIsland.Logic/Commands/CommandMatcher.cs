namespace MailIsland.Logic.Commands;

/// <summary>指令匹配器。只处理邮件标题，不读取正文和发件人。</summary>
public static class CommandMatcher
{
    public static bool Matches(string? subject, string? command, CommandMatchMode mode)
    {
        var title = (subject ?? "").Trim();
        var text = (command ?? "").Trim();
        if (text.Length == 0)
        {
            return false;
        }

        return mode switch
        {
            CommandMatchMode.Exact => string.Equals(title, text, StringComparison.OrdinalIgnoreCase),
            CommandMatchMode.Contains => title.Contains(text, StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}
