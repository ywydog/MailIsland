using MailIsland.Logic.Html;
using Xunit;

namespace MailIsland.Logic.Tests;

public class HtmlSanitizerTests
{
    [Fact]
    public void RemovesScriptTagsAndContent()
    {
        var html = "<p>你好</p><script>alert(1)</script>";
        var clean = HtmlSanitizer.Sanitize(html);
        Assert.DoesNotContain("alert", clean);
        Assert.Contains("你好", clean);
    }

    [Fact]
    public void RemovesEventAttributes()
    {
        var html = "<a href=\"https://x.com\" onclick=\"evil()\">链接</a>";
        var clean = HtmlSanitizer.Sanitize(html);
        Assert.DoesNotContain("onclick", clean, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("https://x.com", clean);
    }

    [Fact]
    public void RemovesJavascriptUri()
    {
        var html = "<a href=\"javascript:alert(1)\">x</a>";
        var clean = HtmlSanitizer.Sanitize(html);
        Assert.DoesNotContain("javascript:", clean, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PreservesPlainText()
    {
        Assert.Equal("hello", HtmlSanitizer.Sanitize("hello"));
    }

    [Fact]
    public void NullOrWhitespace()
    {
        Assert.Equal("", HtmlSanitizer.Sanitize(null));
        Assert.Equal("", HtmlSanitizer.Sanitize("   "));
    }

    [Fact]
    public void PreservesCidImageSource()
    {
        var clean = HtmlSanitizer.Sanitize("<img src=\"cid:image001@abc\" />");
        Assert.Contains("cid:image001@abc", clean);
    }

    [Fact]
    public void NormalizesProtocolRelativeImageAndLink()
    {
        var clean = HtmlSanitizer.Sanitize(
            "<a href=\"//example.com/a\">链接</a><img src=\"//cdn.example.com/a.png\" />");

        Assert.Contains("https://example.com/a", clean);
        Assert.Contains("https://cdn.example.com/a.png", clean);
    }

    [Fact]
    public void RemovesHiddenElements()
    {
        var clean = HtmlSanitizer.Sanitize(
            "<div style=\"display:none\">隐藏</div><p style=\"visibility:hidden\">也隐藏</p><p>正文</p>");

        Assert.DoesNotContain("隐藏", clean);
        Assert.Contains("正文", clean);
    }

    [Fact]
    public void RemovesDataImageSource()
    {
        var clean = HtmlSanitizer.Sanitize("<img src=\"data:image/png;base64,AAAA\" />");
        Assert.DoesNotContain("data:", clean);
    }

    [Fact]
    public void RemovesFormControlsButKeepsText()
    {
        var html = "<form><button>提交</button><p>说明</p><input value=\"x\" /></form>";
        var clean = HtmlSanitizer.Sanitize(html);

        Assert.DoesNotContain("<form", clean);
        Assert.DoesNotContain("<button", clean);
        Assert.DoesNotContain("<input", clean);
        Assert.Contains("提交", clean);
        Assert.Contains("说明", clean);
    }

    [Fact]
    public void ToPlainText_RemovesTagsAndScripts()
    {
        var html = "<p>你好 <b>世界</b></p><script>alert(1)</script><style>.x{}</style>";
        var text = HtmlSanitizer.ToPlainText(html);

        Assert.Contains("你好", text);
        Assert.Contains("世界", text);
        Assert.DoesNotContain("alert", text);
        Assert.DoesNotContain("<", text);
    }

    [Fact]
    public void ToPlainText_DecodesEntities()
    {
        Assert.Equal("a & b", HtmlSanitizer.ToPlainText("a &amp; b"));
    }

    [Fact]
    public void ToPlainText_NullReturnsEmpty()
    {
        Assert.Equal("", HtmlSanitizer.ToPlainText(null));
    }
}