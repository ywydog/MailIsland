using MailIsland.Logic.Config;
using MailIsland.Logic.Mail;

namespace MailIsland.Logic.Contacts;

/// <summary>一次通讯组解析的结果。</summary>
public sealed class ContactGroupResolution
{
    /// <summary>可用收件人（已按邮箱去重，保留第一次出现的名字）。</summary>
    public List<ContactGroupMember> Members { get; } = new();

    /// <summary>找不到的通讯组 Id。</summary>
    public List<string> MissingGroupIds { get; } = new();

    /// <summary>邮箱格式不对、会被跳过的成员。</summary>
    public List<string> InvalidMembers { get; } = new();
}

/// <summary>把指令选择的通讯组展开成收件人列表。</summary>
public static class ContactGroupResolver
{
    public static ContactGroupResolution Resolve(
        IEnumerable<string>? groupIds,
        IEnumerable<ContactGroup>? groups)
    {
        var result = new ContactGroupResolution();
        var groupMap = new Dictionary<string, ContactGroup>(StringComparer.Ordinal);
        foreach (var group in groups ?? Enumerable.Empty<ContactGroup>())
        {
            if (!string.IsNullOrWhiteSpace(group.Id))
            {
                groupMap[group.Id] = group;
            }
        }

        var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var groupId in groupIds ?? Enumerable.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(groupId))
            {
                continue;
            }

            if (!groupMap.TryGetValue(groupId, out var group))
            {
                result.MissingGroupIds.Add(groupId);
                continue;
            }

            foreach (var member in group.Members ?? new List<ContactGroupMember>())
            {
                var email = (member.Email ?? "").Trim();
                if (!EmailAddressValidator.IsValid(email))
                {
                    result.InvalidMembers.Add(
                        string.IsNullOrWhiteSpace(member.Name) ? email : $"{member.Name} <{email}>");
                    continue;
                }

                if (!seenEmails.Add(email))
                {
                    continue;
                }

                result.Members.Add(new ContactGroupMember
                {
                    Id = member.Id,
                    Name = (member.Name ?? "").Trim(),
                    Email = email
                });
            }
        }

        return result;
    }
}
