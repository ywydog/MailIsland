using MailIsland.Logic.Config;
using MailIsland.Logic.Contacts;
using Xunit;

namespace MailIsland.Logic.Tests;

public class ContactGroupResolverTests
{
    [Fact]
    public void Resolve_MergesGroupsInSelectedOrder()
    {
        var groups = new List<ContactGroup>
        {
            Group("a", ("甲", "a@qq.com"), ("乙", "b@qq.com")),
            Group("b", ("丙", "c@qq.com"))
        };

        var result = ContactGroupResolver.Resolve(new[] { "b", "a" }, groups);

        Assert.Equal(new[] { "c@qq.com", "a@qq.com", "b@qq.com" },
            result.Members.Select(m => m.Email));
    }

    [Fact]
    public void Resolve_DeduplicatesEmailIgnoringCase()
    {
        var groups = new List<ContactGroup>
        {
            Group("a", ("甲", "Same@qq.com")),
            Group("b", ("乙", "same@QQ.com"))
        };

        var result = ContactGroupResolver.Resolve(new[] { "a", "b" }, groups);

        var member = Assert.Single(result.Members);
        Assert.Equal("Same@qq.com", member.Email);
        Assert.Equal("甲", member.Name);
    }

    [Fact]
    public void Resolve_SkipsInvalidMembersAndMissingGroups()
    {
        var groups = new List<ContactGroup>
        {
            Group("a", ("甲", "ok@qq.com"), ("坏地址", "not-an-email"))
        };

        var result = ContactGroupResolver.Resolve(new[] { "a", "missing" }, groups);

        Assert.Single(result.Members);
        Assert.Single(result.InvalidMembers);
        Assert.Single(result.MissingGroupIds);
    }

    private static ContactGroup Group(string id, params (string Name, string Email)[] members) => new()
    {
        Id = id,
        Name = id,
        Members = members.Select(m => new ContactGroupMember
        {
            Name = m.Name,
            Email = m.Email
        }).ToList()
    };
}
