namespace MailIsland.Logic.Config;

/// <summary>通讯组：一组收件人，供指令库选择。</summary>
public sealed class ContactGroup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public List<ContactGroupMember> Members { get; set; } = new();
}

/// <summary>通讯组里的一个收件人。</summary>
public sealed class ContactGroupMember
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
}
