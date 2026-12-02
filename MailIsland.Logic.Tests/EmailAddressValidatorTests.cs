using MailIsland.Logic.Mail;
using Xunit;

namespace MailIsland.Logic.Tests;

public class EmailAddressValidatorTests
{
    [Theory]
    [InlineData("teacher@qq.com")]
    [InlineData("a.b+c@exmail.qq.com")]
    [InlineData("  user@163.com  ")]
    public void ValidAddresses(string address)
    {
        Assert.True(EmailAddressValidator.IsValid(address));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("a b@qq.com")]
    [InlineData("张三 <teacher@qq.com>")]
    public void InvalidAddresses(string address)
    {
        Assert.False(EmailAddressValidator.IsValid(address));
    }
}
