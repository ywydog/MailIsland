using MailIsland.Logic.Config;
using Xunit;

namespace MailIsland.Logic.Tests;

public class PageSettingsTests
{
    [Fact]
    public void Defaults_HideSentAndCommandLibraryPages()
    {
        var pages = new MailIslandPageSettings();

        Assert.True(pages.AccountPage);
        Assert.False(pages.SentPage);
        Assert.True(pages.NotifyPage);
        Assert.True(pages.ContactGroupsPage);
        Assert.False(pages.CommandLibraryPage);
    }

    [Fact]
    public void Normalize_DisablesCommandLibraryWhenContactGroupsDisabled()
    {
        var pages = new MailIslandPageSettings
        {
            ContactGroupsPage = false,
            CommandLibraryPage = true,
        };

        var changed = pages.Normalize();

        Assert.True(changed);
        Assert.False(pages.CommandLibraryPage);
    }

    [Fact]
    public void Normalize_KeepsCommandLibraryWhenContactGroupsEnabled()
    {
        var pages = new MailIslandPageSettings
        {
            ContactGroupsPage = true,
            CommandLibraryPage = true,
        };

        var changed = pages.Normalize();

        Assert.False(changed);
        Assert.True(pages.CommandLibraryPage);
    }
}
