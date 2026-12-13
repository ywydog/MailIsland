using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace MailIsland.Logic.Html;

/// <summary>HTML 净化器：移除脚本/事件属性/危险 URI，返回净化后 HTML。</summary>
public static class HtmlSanitizer
{
    private static readonly HashSet<string> AllowedHrefSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "http", "https", "mailto",
    };

    /// <summary>src 白名单：仅允许 http/https 与 cid（正文内嵌图片）。不放行 data:，避免任意内联内容随正文加载。</summary>
    private static readonly HashSet<string> AllowedSrcSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "http", "https", "cid",
    };

    public static string Sanitize(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;

        var doc = new HtmlDocument();
        doc.OptionOutputOriginalCase = false;
        doc.LoadHtml(html);

        foreach (var node in doc.DocumentNode.Descendants().ToList())
        {
            if (node.NodeType == HtmlNodeType.Comment)
            {
                node.Remove();
                continue;
            }

            // script/style 整体删除（含内容），iframe/object/embed 删除节点但保留子内容文本
            var name = node.Name.ToLowerInvariant();
            if (IsHidden(node))
            {
                node.Remove();
                continue;
            }

            if (name is "script" or "style")
            {
                node.Remove();
                continue;
            }
            if (name is "iframe" or "object" or "embed" or "form" or "input" or "button")
            {
                // 删除节点本身但保留子内容（如按钮文字、iframe 回退文本），这些文字仍可读
                node.ParentNode?.RemoveChild(node, keepGrandChildren: true);
                continue;
            }

            // 移除事件属性（on*）
            var attrsToRemove = node.Attributes
                .Where(a => a.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (var a in attrsToRemove) node.Attributes.Remove(a);

            // href 只允许 http/https/mailto
            var href = node.Attributes["href"];
            if (href != null)
            {
                var val = NormalizeProtocolRelative(href.Value.Trim());
                if (!IsAllowedUri(val, AllowedHrefSchemes))
                    node.Attributes.Remove("href");
                else if (val != href.Value)
                    href.Value = val;
            }

            // src 只允许 http/https
            var src = node.Attributes["src"];
            if (src != null)
            {
                var val = NormalizeProtocolRelative(src.Value.Trim());
                if (!IsAllowedUri(val, AllowedSrcSchemes))
                    node.Attributes.Remove("src");
                else if (val != src.Value)
                    src.Value = val;
            }
        }

        return doc.DocumentNode.WriteTo();
    }

    /// <summary>把 HTML 转为纯文本（去除脚本/样式并压缩空白），用于关键词匹配与提醒正文。</summary>
    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;

        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var removable = doc.DocumentNode.SelectNodes("//script|//style");
        if (removable != null)
        {
            foreach (var node in removable.ToList()) node.Remove();
        }

        var text = HtmlEntity.DeEntitize(doc.DocumentNode.InnerText);
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        text = Regex.Replace(text, "[ \\t\\f\\v]+", " ");
        text = Regex.Replace(text, " *\\n *", "\n");
        text = Regex.Replace(text, "\\n{3,}", "\n\n");
        return text.Trim();
    }

    /// <summary>把邮件里常见的 //cdn.example.com/a.png 补成 https 地址。</summary>
    private static string NormalizeProtocolRelative(string value) =>
        value.StartsWith("//", StringComparison.Ordinal) ? "https:" + value : value;

    private static bool IsHidden(HtmlNode node)
    {
        if (node.Attributes["hidden"] != null)
        {
            return true;
        }

        var style = Regex.Replace(node.GetAttributeValue("style", ""), "\\s+", "");
        return style.Contains("display:none", StringComparison.OrdinalIgnoreCase) ||
               style.Contains("visibility:hidden", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAllowedUri(string value, HashSet<string> allowedSchemes)
    {
        // 相对路径（同站链接）放行；绝对路径需 scheme 白名单
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
            return allowedSchemes.Contains(uri.Scheme);
        // 相对链接（如 /path、./x、#anchor）安全放行
        return !value.StartsWith("//", StringComparison.Ordinal) &&
               !value.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase);
    }
}