namespace MailIsland.Logic.Config;

/// <summary>插件设置页的注册开关；收件箱与关于页固定显示，不在此列。</summary>
public sealed class MailIslandPageSettings
{
    public bool AccountPage { get; set; } = true;
    public bool SentPage { get; set; }
    public bool NotifyPage { get; set; } = true;
    public bool ContactGroupsPage { get; set; } = true;
    public bool CommandLibraryPage { get; set; }

    /// <summary>收敛依赖关系：指令库页面必须建立在通讯组页面之上。</summary>
    public bool Normalize()
    {
        if (ContactGroupsPage || !CommandLibraryPage)
        {
            return false;
        }

        CommandLibraryPage = false;
        return true;
    }

    public MailIslandPageSettings Clone() => new()
    {
        AccountPage = AccountPage,
        SentPage = SentPage,
        NotifyPage = NotifyPage,
        ContactGroupsPage = ContactGroupsPage,
        CommandLibraryPage = CommandLibraryPage,
    };
}
