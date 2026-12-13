using System.Diagnostics;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using HtmlAgilityPack;
using MailIsland.Logic.Html;

namespace MailIsland.Services;

/// <summary>
/// 把净化后的 HTML 转换为一组可显示的 Avalonia 元素，适配深浅色。
/// <para>保留段落、标题、列表、表格、引用与换行的结构；内嵌图片直接显示，远程图片仅在用户允许时加载。</para>
/// </summary>
public static class HtmlToAvaloniaRenderer
{
    private const int MaxImagesPerMail = 20;
    private const double MaxImageWidth = 520;

    private static readonly FontFamily MonospaceFont = new("Consolas, Menlo, monospace");

    /// <summary>构建邮件正文展示面板（无正文时返回提示文本）。</summary>
    public static Control Build(
        string? html,
        string? fallbackPlainText = null,
        bool loadRemoteImages = false,
        InlineImageResolver? inlineResolver = null)
    {
        var clean = HtmlSanitizer.Sanitize(html);
        var panel = new StackPanel { Spacing = 8 };

        if (string.IsNullOrWhiteSpace(clean))
        {
            AddFallbackText(panel, fallbackPlainText);
            return panel;
        }

        var doc = new HtmlDocument();
        doc.LoadHtml(clean);

        var nodes = doc.DocumentNode.SelectNodes("//body/*") ?? doc.DocumentNode.ChildNodes;
        var context = new RenderContext
        {
            LoadRemoteImages = loadRemoteImages,
            InlineResolver = inlineResolver,
            Lifetime = new BitmapLifetime(),
        };
        panel.DetachedFromVisualTree += (_, _) => context.Lifetime.DisposeAll();

        foreach (var node in nodes)
        {
            if (node.NodeType == HtmlNodeType.Element)
            {
                AppendNode(panel, node, context, indent: 0);
            }
            else if (node.NodeType == HtmlNodeType.Text)
            {
                var text = NormalizeText(node.InnerText);
                if (!string.IsNullOrWhiteSpace(text)) panel.Children.Add(MakeText(text, 14));
            }
        }

        if (panel.Children.Count == 0)
        {
            AddFallbackText(panel, fallbackPlainText);
        }

        return panel;
    }

    /// <summary>按元素类型把块级节点追加到面板。</summary>
    private static void AppendNode(StackPanel panel, HtmlNode node, RenderContext context, double indent)
    {
        if (IsHidden(node)) return;

        var name = node.Name.ToLowerInvariant();
        switch (name)
        {
            case "script" or "style" or "head" or "title" or "meta" or "link" or "base":
                return;
            case "br":
                panel.Children.Add(new Border { Height = 6 });
                return;
            case "hr":
            {
                var divider = new Border
                {
                    Height = 1,
                    Margin = new Thickness(indent, 4, 0, 4),
                };
                divider[!Border.BackgroundProperty] =
                    new DynamicResourceExtension("DividerStrokeColorDefaultBrush");
                panel.Children.Add(divider);
                return;
            }
            case "ul" or "ol":
                AppendList(panel, node, context, indent, ordered: name == "ol");
                return;
            case "li":
                AppendFlow(panel, node, context, fontSize: 14, indent, prefix: "• ",
                    alignment: GetTextAlignment(node));
                return;
            case "table":
                AppendTable(panel, node, context, indent);
                return;
            case "blockquote":
                AppendQuote(panel, node, context, indent);
                return;
            case "pre":
                AppendPre(panel, node, indent);
                return;
            case "h1":
                AppendFlow(panel, node, context, fontSize: 22, indent, bold: true,
                    alignment: GetTextAlignment(node));
                return;
            case "h2":
                AppendFlow(panel, node, context, fontSize: 20, indent, bold: true,
                    alignment: GetTextAlignment(node));
                return;
            case "h3":
                AppendFlow(panel, node, context, fontSize: 18, indent, bold: true,
                    alignment: GetTextAlignment(node));
                return;
            case "h4" or "h5" or "h6":
                AppendFlow(panel, node, context, fontSize: 16, indent, bold: true,
                    alignment: GetTextAlignment(node));
                return;
            default:
                AppendFlow(panel, node, context, fontSize: 14, indent,
                    alignment: GetTextAlignment(node));
                return;
        }
    }

    /// <summary>渲染普通段落/容器：文本与图片按顺序排版，嵌套块级元素单独成块。</summary>
    private static void AppendFlow(
        StackPanel panel,
        HtmlNode node,
        RenderContext context,
        double fontSize,
        double indent,
        string prefix = "",
        bool bold = false,
        TextAlignment? alignment = null)
    {
        var writer = new FlowWriter(panel, indent, fontSize, prefix, bold, alignment);
        var style = ApplyInlineStyle(node, new InlineStyle(bold, false, false, false, false, null, null));
        AppendInlineChildren(node, writer, context, style);
    }

    /// <summary>递归渲染行内内容，保留加粗、斜体、下划线、删除线与等宽字体。</summary>
    private static void AppendInlineChildren(
        HtmlNode node, FlowWriter writer, RenderContext context, InlineStyle style)
    {
        foreach (var child in node.ChildNodes)
        {
            if (child.NodeType == HtmlNodeType.Text)
            {
                writer.AddText(NormalizeText(child.InnerText), style);
                continue;
            }
            if (child.NodeType != HtmlNodeType.Element) continue;
            if (IsHidden(child)) continue;

            var name = child.Name.ToLowerInvariant();
            if (name is "script" or "style" or "head" or "title" or "meta" or "link" or "base") continue;

            if (name == "br")
            {
                writer.AddLineBreak();
                continue;
            }

            if (name == "img")
            {
                var image = CreateImage(child, context);
                if (image != null) writer.AddBlock(image);
                continue;
            }

            // 链接：仅放行 http/https/mailto，点击后交给系统浏览器处理
            if (name == "a")
            {
                var href = child.GetAttributeValue("href", "").Trim();
                var linkText = NormalizeText(child.InnerText);
                if (linkText.Length > 0 && TryCreateExternalUri(href, out var uri))
                {
                    writer.AddLink(linkText, uri, ApplyInlineStyle(child, style));
                }
                else
                {
                    AppendInlineChildren(child, writer, context, style);
                }
                continue;
            }

            // 块级元素出现在行内容里时，独立成块并增加缩进
            if (IsBlockElement(name))
            {
                var blockPanel = new StackPanel { Spacing = 6 };
                var blockIndent = name is "ul" or "ol" or "blockquote" or "pre" ? 16 : 0;
                AppendNode(blockPanel, child, context, blockIndent);
                writer.AddBlock(blockPanel);
                continue;
            }

            var next = ApplyInlineStyle(child, style);
            switch (name)
            {
                case "b" or "strong":
                    next = next with { Bold = true };
                    break;
                case "i" or "em" or "cite":
                    next = next with { Italic = true };
                    break;
                case "u" or "ins":
                    next = next with { Underline = true };
                    break;
                case "s" or "strike" or "del":
                    next = next with { Strikethrough = true };
                    break;
                case "code" or "kbd" or "samp" or "tt":
                    next = next with { Monospace = true };
                    break;
            }

            AppendInlineChildren(child, writer, context, next);
        }
    }

    /// <summary>渲染有序/无序列表，保留项目符号与嵌套缩进。</summary>
    private static void AppendList(StackPanel panel, HtmlNode node, RenderContext context, double indent, bool ordered)
    {
        var items = node.ChildNodes
            .Where(child => child.NodeType == HtmlNodeType.Element &&
                            child.Name.Equals("li", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (items.Count == 0)
        {
            AppendFlow(panel, node, context, fontSize: 14, indent);
            return;
        }

        var index = ordered && int.TryParse(node.GetAttributeValue("start", ""), out var start) && start > 0
            ? start
            : 1;
        foreach (var item in items)
        {
            AppendFlow(panel, item, context, fontSize: 14, indent,
                prefix: ordered ? $"{index++}. " : "• ",
                alignment: GetTextAlignment(item));
        }
    }

    /// <summary>把表格按行渲染为横向排列的单元格文本，避免整张大表被压成一行。</summary>
    private static void AppendTable(StackPanel panel, HtmlNode node, RenderContext context, double indent)
    {
        var rows = node.Descendants("tr")
            .Where(row => !HasNestedTableAncestor(row, node))
            .ToList();

        if (rows.Count == 0)
        {
            AppendFlow(panel, node, context, fontSize: 14, indent);
            return;
        }

        foreach (var row in rows)
        {
            var cells = row.ChildNodes
                .Where(child => child.NodeType == HtmlNodeType.Element &&
                                (child.Name.Equals("td", StringComparison.OrdinalIgnoreCase) ||
                                 child.Name.Equals("th", StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (cells.Count == 0) continue;

            var rowPanel = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(indent, 2, 0, 2),
            };

            foreach (var cell in cells)
            {
                var isHeader = cell.Name.Equals("th", StringComparison.OrdinalIgnoreCase);
                var cellPanel = new StackPanel
                {
                    Spacing = 4,
                    MinWidth = 60,
                    MaxWidth = 280,
                };
                AppendFlow(cellPanel, cell, context, fontSize: 13, indent: 0,
                    bold: isHeader, alignment: GetTextAlignment(cell));

                if (cellPanel.Children.Count == 0) continue;

                rowPanel.Children.Add(new Border
                {
                    Child = cellPanel,
                    Padding = new Thickness(0, 2, 24, 2),
                });
            }

            if (rowPanel.Children.Count > 0) panel.Children.Add(rowPanel);
        }
    }

    /// <summary>引用块：左侧竖线 + 缩进。</summary>
    private static void AppendQuote(StackPanel panel, HtmlNode node, RenderContext context, double indent)
    {
        var content = new StackPanel { Spacing = 6 };
        foreach (var child in node.ChildNodes)
        {
            if (child.NodeType == HtmlNodeType.Text)
            {
                var text = NormalizeText(child.InnerText);
                if (text.Length > 0)
                {
                    content.Children.Add(MakeText(text, 14, indent: 0, italic: true));
                }
                continue;
            }

            if (child.NodeType == HtmlNodeType.Element)
            {
                AppendNode(content, child, context, indent: 0);
            }
        }

        var border = new Border
        {
            BorderThickness = new Thickness(3, 0, 0, 0),
            Padding = new Thickness(10, 0, 0, 0),
            Margin = new Thickness(indent, 0, 0, 0),
            Child = content,
        };
        border[!Border.BorderBrushProperty] = new DynamicResourceExtension("DividerStrokeColorDefaultBrush");
        panel.Children.Add(border);
    }

    /// <summary>预格式化文本：保留空白，使用等宽字体。</summary>
    private static void AppendPre(StackPanel panel, HtmlNode node, double indent)
    {
        var text = HtmlEntity.DeEntitize(node.InnerText).Trim('\r', '\n');
        if (text.Length == 0) return;

        var block = new SelectableTextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            FontFamily = MonospaceFont,
            LineHeight = 18,
            Margin = new Thickness(indent, 0, 0, 0),
        };
        block[!SelectableTextBlock.ForegroundProperty] =
            new DynamicResourceExtension("TextFillColorPrimaryBrush");
        panel.Children.Add(block);
    }

    /// <summary>创建图片控件；内嵌图片直接加载，远程图片受开关控制。</summary>
    private static Control? CreateImage(HtmlNode node, RenderContext context)
    {
        if (context.ImageBudget <= 0) return null;

        var src = node.GetAttributeValue("src", "").Trim();
        var alt = node.GetAttributeValue("alt", "");

        if (src.StartsWith("cid:", StringComparison.OrdinalIgnoreCase))
        {
            if (context.InlineResolver == null) return CreateImagePlaceholder(alt);

            var contentId = src[4..];
            if (!context.InlineResolver.Contains(contentId)) return CreateImagePlaceholder(alt);

            context.ImageBudget--;
            return CreateImageControl(
                alt, () => LoadInlineImageAsync(context.InlineResolver, contentId), context.Lifetime);
        }

        if (src.StartsWith("//", StringComparison.Ordinal))
        {
            src = "https:" + src;
        }

        if (!Uri.TryCreate(src, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;

        // 远程图片默认不加载，避免跟踪像素；用户可点“显示图片”后再渲染
        if (!context.LoadRemoteImages)
        {
            return IsTrackingPixel(node) ? null : CreateImagePlaceholder(alt, isRemote: true);
        }

        context.ImageBudget--;
        return CreateImageControl(alt, () => LoadRemoteImageAsync(uri), context.Lifetime);
    }

    /// <summary>跳过 1×1 跟踪像素，避免正文被“远程图片未加载”占位刷屏。</summary>
    private static bool IsTrackingPixel(HtmlNode node)
    {
        static bool IsTiny(string value) =>
            int.TryParse(value.Trim().TrimEnd('p', 'x'), out var size) && size is > 0 and <= 2;

        return IsTiny(node.GetAttributeValue("width", "")) ||
               IsTiny(node.GetAttributeValue("height", "")) ||
               Regex.IsMatch(node.GetAttributeValue("style", ""),
                   @"(?:width|height)\s*:\s*[12]px", RegexOptions.IgnoreCase);
    }

    private static Control CreateImagePlaceholder(string alt, bool isRemote = false)
    {
        var text = !string.IsNullOrWhiteSpace(alt)
            ? $"{(isRemote ? "远程图片" : "图片")}：{alt.Trim()}"
            : isRemote ? "[远程图片未加载]" : "[图片]";
        var placeholder = new TextBlock
        {
            Text = text,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 2),
        };
        placeholder[!TextBlock.ForegroundProperty] =
            new DynamicResourceExtension("TextFillColorTertiaryBrush");
        return placeholder;
    }

    private static Control CreateImageControl(string alt, Func<Task<Bitmap?>> load, BitmapLifetime lifetime)
    {
        var image = new Image
        {
            MaxWidth = MaxImageWidth,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left,
            IsVisible = false,
        };

        var fallback = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(alt) ? "[图片]" : $"[图片：{alt.Trim()}]",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
        };
        fallback[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("TextFillColorTertiaryBrush");

        if (!string.IsNullOrWhiteSpace(alt)) ToolTip.SetTip(image, alt.Trim());

        var host = new StackPanel { Spacing = 2 };
        host.Children.Add(image);
        host.Children.Add(fallback);

        _ = LoadImageAsync(image, fallback, load, lifetime);
        return host;
    }

    private static async Task LoadImageAsync(
        Image image, TextBlock fallback, Func<Task<Bitmap?>> load, BitmapLifetime lifetime)
    {
        Bitmap? bitmap = null;
        try
        {
            bitmap = await load().ConfigureAwait(false);
        }
        catch
        {
            // 单张图片失败不影响正文
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (bitmap == null)
            {
                fallback.IsVisible = true;
                return;
            }

            if (lifetime.IsDisposed)
            {
                bitmap.Dispose();
                return;
            }

            lifetime.Add(bitmap);
            image.Source = bitmap;
            image.IsVisible = true;
        });
    }

    private static async Task<Bitmap?> LoadRemoteImageAsync(Uri uri)
    {
        var bytes = await RemoteImageLoader.LoadBytesAsync(uri).ConfigureAwait(false);
        return DecodeBitmap(bytes);
    }

    private static async Task<Bitmap?> LoadInlineImageAsync(InlineImageResolver resolver, string contentId)
    {
        var bytes = await resolver.LoadAsync(contentId).ConfigureAwait(false);
        return DecodeBitmap(bytes);
    }

    private static Bitmap? DecodeBitmap(byte[]? bytes)
    {
        if (bytes is not { Length: > 0 }) return null;

        using var stream = new MemoryStream(bytes);
        return new Bitmap(stream);
    }

    private static bool IsBlockElement(string name) => name is
        "p" or "div" or "section" or "article" or "header" or "footer" or "main" or "aside" or "nav" or
        "center" or "address" or "figure" or "figcaption" or "dl" or "dt" or "dd" or
        "ul" or "ol" or "li" or "table" or "blockquote" or "pre" or "hr" or
        "h1" or "h2" or "h3" or "h4" or "h5" or "h6";

    private static bool HasNestedTableAncestor(HtmlNode row, HtmlNode table)
    {
        for (var parent = row.ParentNode; parent != null && parent != table; parent = parent.ParentNode)
        {
            if (parent.Name.Equals("table", StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    private static void AddFallbackText(StackPanel panel, string? fallbackPlainText)
    {
        panel.Children.Add(MakeText(
            string.IsNullOrWhiteSpace(fallbackPlainText) ? "(无正文)" : fallbackPlainText,
            14));
    }

    private static SelectableTextBlock MakeText(
        string text, double fontSize, double indent = 0, bool bold = false, bool italic = false)
    {
        var block = new SelectableTextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = fontSize,
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
            FontStyle = italic ? FontStyle.Italic : FontStyle.Normal,
            LineHeight = Math.Round(fontSize * 1.45, 1),
            Margin = new Thickness(indent, 0, 0, 0),
        };
        block[!SelectableTextBlock.ForegroundProperty] =
            new DynamicResourceExtension("TextFillColorPrimaryBrush");
        return block;
    }

    /// <summary>支持邮件中最常见的行内 CSS：字重、斜体、下划线、颜色与字号。</summary>
    private static InlineStyle ApplyInlineStyle(HtmlNode node, InlineStyle style)
    {
        var result = style;
        var declarations = node.GetAttributeValue("style", "");
        foreach (var declaration in declarations.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = declaration.IndexOf(':');
            if (separator <= 0) continue;

            var name = declaration[..separator].Trim().ToLowerInvariant();
            var value = declaration[(separator + 1)..]
                .Replace("!important", "", StringComparison.OrdinalIgnoreCase)
                .Trim();
            if (name.Length == 0 || value.Length == 0) continue;

            switch (name)
            {
                case "font-weight":
                    if (value.Equals("bold", StringComparison.OrdinalIgnoreCase) ||
                        value.Equals("bolder", StringComparison.OrdinalIgnoreCase) ||
                        (int.TryParse(value, out var weight) && weight >= 600))
                    {
                        result = result with { Bold = true };
                    }
                    break;
                case "font-style":
                    if (value.Equals("italic", StringComparison.OrdinalIgnoreCase) ||
                        value.Equals("oblique", StringComparison.OrdinalIgnoreCase))
                    {
                        result = result with { Italic = true };
                    }
                    break;
                case "text-decoration":
                case "text-decoration-line":
                    if (value.Contains("underline", StringComparison.OrdinalIgnoreCase))
                    {
                        result = result with { Underline = true };
                    }
                    if (value.Contains("line-through", StringComparison.OrdinalIgnoreCase))
                    {
                        result = result with { Strikethrough = true };
                    }
                    break;
                case "color":
                    if (IsValidColor(value)) result = result with { Color = value };
                    break;
                case "font-size":
                    if (TryParseFontSize(value, out var fontSize))
                    {
                        result = result with { FontSize = fontSize };
                    }
                    break;
                case "font-family":
                    if (value.Contains("monospace", StringComparison.OrdinalIgnoreCase) ||
                        value.Contains("courier", StringComparison.OrdinalIgnoreCase) ||
                        value.Contains("consolas", StringComparison.OrdinalIgnoreCase))
                    {
                        result = result with { Monospace = true };
                    }
                    break;
            }
        }

        if (node.Name.Equals("font", StringComparison.OrdinalIgnoreCase))
        {
            var color = node.GetAttributeValue("color", "");
            if (IsValidColor(color)) result = result with { Color = color };

            var face = node.GetAttributeValue("face", "");
            if (face.Contains("monospace", StringComparison.OrdinalIgnoreCase) ||
                face.Contains("courier", StringComparison.OrdinalIgnoreCase))
            {
                result = result with { Monospace = true };
            }
        }

        return result;
    }

    private static bool TryParseFontSize(string value, out double fontSize)
    {
        fontSize = 0;
        var text = value.Trim().ToLowerInvariant();
        double number;
        if (text.EndsWith("px", StringComparison.Ordinal))
        {
            if (!double.TryParse(text[..^2], out number)) return false;
        }
        else if (text.EndsWith("pt", StringComparison.Ordinal))
        {
            if (!double.TryParse(text[..^2], out number)) return false;
            number *= 4d / 3d;
        }
        else if (text.EndsWith("rem", StringComparison.Ordinal))
        {
            if (!double.TryParse(text[..^3], out number)) return false;
            number *= 14;
        }
        else if (text.EndsWith("em", StringComparison.Ordinal))
        {
            if (!double.TryParse(text[..^2], out number)) return false;
            number *= 14;
        }
        else
        {
            return false;
        }

        fontSize = Math.Clamp(number, 10, 28);
        return true;
    }

    private static bool IsValidColor(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;

        try
        {
            Brush.Parse(value.Trim());
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static TextAlignment? GetTextAlignment(HtmlNode node)
    {
        var align = node.GetAttributeValue("align", "").Trim();
        if (align.Length == 0)
        {
            var style = node.GetAttributeValue("style", "");
            foreach (var declaration in style.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var separator = declaration.IndexOf(':');
                if (separator <= 0) continue;
                if (declaration[..separator].Trim().Equals("text-align", StringComparison.OrdinalIgnoreCase))
                {
                    align = declaration[(separator + 1)..]
                        .Replace("!important", "", StringComparison.OrdinalIgnoreCase)
                        .Trim();
                    break;
                }
            }
        }

        return align.ToLowerInvariant() switch
        {
            "left" => TextAlignment.Left,
            "center" => TextAlignment.Center,
            "right" => TextAlignment.Right,
            "justify" => TextAlignment.Justify,
            _ => null,
        };
    }

    private static bool IsHidden(HtmlNode node)
    {
        if (node.Attributes["hidden"] != null) return true;

        var style = Regex.Replace(node.GetAttributeValue("style", ""), "\\s+", "");
        return style.Contains("display:none", StringComparison.OrdinalIgnoreCase) ||
               style.Contains("visibility:hidden", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>解码实体并折叠 HTML 空白（换行、缩进、制表符），避免源码格式影响正文。</summary>
    private static string NormalizeText(string raw)
    {
        var text = HtmlEntity.DeEntitize(raw);
        return text.Length == 0 ? "" : Regex.Replace(text, "[ \\t\\r\\n\\f\\v]+", " ");
    }

    /// <summary>只放行能交给系统打开的外部链接。</summary>
    private static bool TryCreateExternalUri(string value, out Uri uri)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var parsed) &&
            (parsed.Scheme == Uri.UriSchemeHttp ||
             parsed.Scheme == Uri.UriSchemeHttps ||
             parsed.Scheme == Uri.UriSchemeMailto))
        {
            uri = parsed;
            return true;
        }

        uri = null!;
        return false;
    }

    private static void OpenUri(Uri uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // 系统没有可用的浏览器/邮件客户端时忽略
        }
    }

    private sealed class RenderContext
    {
        public bool LoadRemoteImages { get; init; }
        public InlineImageResolver? InlineResolver { get; init; }
        public BitmapLifetime Lifetime { get; init; } = new();
        public int ImageBudget { get; set; } = MaxImagesPerMail;
    }

    /// <summary>跟踪正文中创建的位图，正文控件离开可视化树时统一释放。</summary>
    private sealed class BitmapLifetime
    {
        private readonly List<Bitmap> _bitmaps = new();

        public bool IsDisposed { get; private set; }

        public void Add(Bitmap bitmap)
        {
            if (IsDisposed)
            {
                bitmap.Dispose();
                return;
            }

            _bitmaps.Add(bitmap);
        }

        public void DisposeAll()
        {
            IsDisposed = true;
            foreach (var bitmap in _bitmaps) bitmap.Dispose();
            _bitmaps.Clear();
        }
    }

    private readonly record struct InlineStyle(
        bool Bold,
        bool Italic,
        bool Underline,
        bool Strikethrough,
        bool Monospace,
        string? Color,
        double? FontSize);

    /// <summary>行内内容写入器：按顺序累积文本，遇到图片/块元素时另起一块。</summary>
    private sealed class FlowWriter(
        StackPanel panel,
        double indent,
        double fontSize,
        string prefix,
        bool bold,
        TextAlignment? alignment)
    {
        private SelectableTextBlock? _current;
        private bool _prefixPending = prefix.Length > 0;

        public void AddText(string text, InlineStyle style)
        {
            if (text.Length == 0) return;
            if (text == " " && _current == null) return;

            var block = EnsureTextBlock();
            block.Inlines!.Add(CreateRun(text, style));
        }

        public void AddLineBreak()
        {
            EnsureTextBlock().Inlines!.Add(new LineBreak());
        }

        /// <summary>在当前行内插入可点击链接，点击后交给系统打开。</summary>
        public void AddLink(string text, Uri uri, InlineStyle style)
        {
            var link = new TextBlock
            {
                Text = text,
                FontSize = style.FontSize ?? fontSize,
                FontFamily = style.Monospace ? MonospaceFont : FontFamily.Default,
                FontWeight = style.Bold ? FontWeight.Bold : FontWeight.Normal,
                FontStyle = style.Italic ? FontStyle.Italic : FontStyle.Normal,
                TextDecorations = TextDecorations.Underline,
                Cursor = new Cursor(StandardCursorType.Hand),
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (style.Color != null && IsValidColor(style.Color))
            {
                link.Foreground = new SolidColorBrush(Color.Parse(style.Color));
            }
            else
            {
                link[!TextBlock.ForegroundProperty] =
                    new DynamicResourceExtension("AccentTextFillColorPrimaryBrush");
            }
            link.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                OpenUri(uri);
            };

            EnsureTextBlock().Inlines!.Add(new InlineUIContainer { Child = link });
        }

        public void AddBlock(Control control)
        {
            if (_prefixPending) EnsureTextBlock();

            _current = null;
            var margin = control.Margin;
            control.Margin = new Thickness(
                margin.Left + indent, margin.Top, margin.Right, margin.Bottom);
            panel.Children.Add(control);
        }

        private SelectableTextBlock EnsureTextBlock()
        {
            if (_current != null) return _current;

            var block = new SelectableTextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = fontSize,
                LineHeight = Math.Round(fontSize * 1.45, 1),
                TextAlignment = alignment ?? TextAlignment.Left,
                Margin = new Thickness(indent, 0, 0, 0),
            };
            block[!SelectableTextBlock.ForegroundProperty] =
                new DynamicResourceExtension("TextFillColorPrimaryBrush");
            panel.Children.Add(block);
            _current = block;

            if (_prefixPending)
            {
                _prefixPending = false;
                block.Inlines!.Add(new Run(prefix)
                {
                    FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
                });
            }

            return block;
        }

        private static Run CreateRun(string text, InlineStyle style)
        {
            var run = new Run(text)
            {
                FontWeight = style.Bold ? FontWeight.Bold : FontWeight.Normal,
                FontStyle = style.Italic ? FontStyle.Italic : FontStyle.Normal,
            };

            if (style.Underline)
            {
                run.TextDecorations = TextDecorations.Underline;
            }
            else if (style.Strikethrough)
            {
                run.TextDecorations = TextDecorations.Strikethrough;
            }

            if (style.FontSize is { } size) run.FontSize = size;
            if (style.Color != null && IsValidColor(style.Color))
            {
                run.Foreground = new SolidColorBrush(Color.Parse(style.Color));
            }
            if (style.Monospace) run.FontFamily = MonospaceFont;
            return run;
        }
    }
}