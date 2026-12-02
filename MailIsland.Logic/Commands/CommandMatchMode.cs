namespace MailIsland.Logic.Commands;

/// <summary>指令和邮件标题的匹配方式。</summary>
public enum CommandMatchMode
{
    /// <summary>标题完全一样（忽略首尾空格和大小写）。</summary>
    Exact = 0,

    /// <summary>标题里包含指令（忽略大小写）。</summary>
    Contains = 1
}
