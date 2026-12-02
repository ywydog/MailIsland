using MailIsland.Logic.Mail;

namespace MailIsland.Services.Commands;

/// <summary>合并手动填写的收件人和指令通讯组后的结果。</summary>
public sealed class CommandRecipientResolution
{
    public List<AddressEntry> Addresses { get; } = new();
    public List<string> InvalidManual { get; } = new();
    public List<string> InvalidGroupMembers { get; } = new();
}

/// <summary>把“手填收件人”和“指令选中的通讯组”合并成一份收件人列表。</summary>
public static class CommandRecipientResolver
{
    public static CommandRecipientResolution Resolve(string? manualTo, bool useCommandGroups)
    {
        var result = new CommandRecipientResolution();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var manual = AddressListParser.Parse(manualTo);
        result.InvalidManual.AddRange(manual.Invalid);
        foreach (var entry in manual.Addresses)
        {
            Add(entry.Name, entry.Address);
        }

        if (useCommandGroups)
        {
            foreach (var member in CommandExecutionContext.Members)
            {
                var email = (member.Email ?? "").Trim();
                if (!EmailAddressValidator.IsValid(email))
                {
                    result.InvalidGroupMembers.Add(
                        string.IsNullOrWhiteSpace(member.Name) ? email : $"{member.Name} <{email}>");
                    continue;
                }

                var name = (member.Name ?? "").Trim();
                Add(string.IsNullOrWhiteSpace(name) ? email : name, email);
            }
        }

        return result;

        void Add(string name, string email)
        {
            if (!seen.Add(email))
            {
                return;
            }

            result.Addresses.Add(new AddressEntry(name, email));
        }
    }
}
