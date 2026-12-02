using MailIsland.Logic.Config;

namespace MailIsland.Services.Commands;

/// <summary>
/// 指令执行时的通讯组上下文。
/// 发送类行动会从这里拿到本次指令选中的收件人。
/// </summary>
public static class CommandExecutionContext
{
    private static readonly AsyncLocal<IReadOnlyList<ContactGroupMember>?> Current = new();

    public static IReadOnlyList<ContactGroupMember> Members =>
        Current.Value ?? Array.Empty<ContactGroupMember>();

    public static IDisposable Begin(IReadOnlyList<ContactGroupMember> members)
    {
        var previous = Current.Value;
        Current.Value = members;
        return new Scope(previous);
    }

    private sealed class Scope(IReadOnlyList<ContactGroupMember>? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
