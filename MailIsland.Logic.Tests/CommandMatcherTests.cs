using MailIsland.Logic.Commands;
using Xunit;

namespace MailIsland.Logic.Tests;

public class CommandMatcherTests
{
    [Fact]
    public void Exact_MatchesAfterTrimAndIgnoreCase()
    {
        Assert.True(CommandMatcher.Matches("  Send Homework  ", "send homework", CommandMatchMode.Exact));
    }

    [Fact]
    public void Exact_DoesNotMatchPartialTitle()
    {
        Assert.False(CommandMatcher.Matches("请发送作业通知", "发送作业", CommandMatchMode.Exact));
    }

    [Fact]
    public void Contains_MatchesPartialTitle()
    {
        Assert.True(CommandMatcher.Matches("请发送作业通知", "发送作业", CommandMatchMode.Contains));
    }

    [Fact]
    public void Contains_IsCaseInsensitive()
    {
        Assert.True(CommandMatcher.Matches("RE: SCREENSHOT please", "screenshot", CommandMatchMode.Contains));
    }

    [Theory]
    [InlineData("", "指令")]
    [InlineData("   ", "指令")]
    [InlineData("标题", "")]
    [InlineData("标题", "   ")]
    public void EmptyTitleOrCommand_DoesNotMatch(string subject, string command)
    {
        Assert.False(CommandMatcher.Matches(subject, command, CommandMatchMode.Contains));
    }
}
