using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MailIsland.Models;

namespace MailIsland.Services;

/// <summary>
/// 生成可在系统浏览器中打开的邮件 HTML。
/// 保留原始 CSS 与表格布局，并把 cid: 内嵌图片转成 data URI。
/// </summary>
public static partial class MailHtmlBrowserPreview
{
    private const int MaxInlineImages = 30;
    private const long MaxTotalInlineBytes = 30L * 1024 * 1024;

    private const string ContentSecurityPolicy =
        "default-src 'none'; " +
        "img-src data: http: https:; " +
        "style-src 'unsafe-inline' http: https:; " +
        "font-src data: http: https:; " +
        "media-src data: http: https:; " +
        "script-src 'none'; " +
        "object-src 'none'; " +
        "frame-src 'none'; " +
        "form-action 'none';";

    private const string PreviewCss = """
        html { background: #eef1f5; color-scheme: light; }
        body {
            box-sizing: border-box;
            max-width: 980px;
            margin: 0 auto;
            padding: 24px 28px;
            background: #ffffff;
            color: #222222;
            font-family: "Microsoft YaHei UI", "Segoe UI", "PingFang SC", sans-serif;
            line-height: 1.55;
            overflow-wrap: anywhere;
        }
        img { max-width: 100%; height: auto; }
        table { max-width: 100%; }
        td, th { word-break: break-word; vertical-align: top; }
        pre, code { white-space: pre-wrap; }
        a { color: #0b63b6; }
        """;

    public static async Task<string> BuildAsync(
        string? html,
        string? plainText,
        IReadOnlyDictionary<string, string>? inlineParts,
        Func<string, Task<byte[]?>> loadInlineImage,
        CancellationToken ct = default)
    {
        var source = string.IsNullOrWhiteSpace(html)
            ? PlainTextToHtml(plainText)
            : html;
        source = await EmbedInlineImagesAsync(source, inlineParts, loadInlineImage, ct);
        return PrepareDocument(source);
    }

    public static async Task<string> WriteTempFileAsync(string html, CancellationToken ct = default)
    {
        var folder = Path.Combine(Path.GetTempPath(), "MailIsland", "previews");
        Directory.CreateDirectory(folder);

        var path = Path.Combine(folder, $"mail-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.html");
        await File.WriteAllTextAsync(path, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), ct);
        CleanupOldFiles(folder);
        return path;
    }

    private static async Task<string> EmbedInlineImagesAsync(
        string html,
        IReadOnlyDictionary<string, string>? inlineParts,
        Func<string, Task<byte[]?>> loadInlineImage,
        CancellationToken ct)
    {
        if (inlineParts is not { Count: > 0 } || html.Contains("cid:", StringComparison.OrdinalIgnoreCase) == false)
        {
            return html;
        }

        var inlineMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (contentId, partSpecifier) in inlineParts)
        {
            inlineMap[MimeContentId.Normalize(contentId)] = partSpecifier;
        }

        var loaded = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var loadedCount = 0;
        long totalBytes = 0;

        var matches = InlineImageRegex().Matches(html);
        foreach (Match match in matches)
        {
            if (loadedCount >= MaxInlineImages || totalBytes >= MaxTotalInlineBytes)
            {
                break;
            }

            var rawContentId = match.Groups["cid"].Value;
            string contentId;
            try
            {
                contentId = MimeContentId.Normalize(Uri.UnescapeDataString(rawContentId));
            }
            catch
            {
                contentId = MimeContentId.Normalize(rawContentId);
            }

            if (contentId.Length == 0 || !inlineMap.ContainsKey(contentId))
            {
                continue;
            }

            if (!loaded.TryGetValue(contentId, out var dataUri))
            {
                byte[]? bytes = null;
                try
                {
                    bytes = await loadInlineImage(contentId).WaitAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // 单张内嵌图片失败不阻断整封邮件
                }

                if (bytes is { Length: > 0 } && bytes.LongLength + totalBytes <= MaxTotalInlineBytes)
                {
                    totalBytes += bytes.LongLength;
                    loadedCount++;
                    dataUri = $"data:{DetectImageMime(bytes)};base64,{Convert.ToBase64String(bytes)}";
                }

                loaded[contentId] = dataUri;
            }

            if (!string.IsNullOrEmpty(dataUri))
            {
                html = html.Replace(match.Value, $"src=\"{dataUri}\"", StringComparison.OrdinalIgnoreCase);
            }
        }

        return html;
    }

    private static string PrepareDocument(string source)
    {
        source = ScriptTagRegex().Replace(source, "");
        source = MetaRefreshRegex().Replace(source, "");
        // 原始 HTML 可能声明 GBK 等编码；字符串已解码并以 UTF-8 写入，必须移除旧声明
        source = CharsetMetaRegex().Replace(source, "");

        var injection =
            "<meta charset=\"utf-8\">" +
            "<meta name=\"referrer\" content=\"no-referrer\">" +
            $"<meta http-equiv=\"Content-Security-Policy\" content=\"{ContentSecurityPolicy}\">" +
            $"<style id=\"mailisland-browser-preview\">{PreviewCss}</style>";

        if (HeadOpenRegex().Match(source) is { Success: true } headMatch)
        {
            return source.Insert(headMatch.Index + headMatch.Length, injection);
        }

        if (BodyOpenRegex().Match(source) is { Success: true } bodyMatch)
        {
            return source.Insert(bodyMatch.Index + bodyMatch.Length, injection);
        }

        return "<!DOCTYPE html><html><head>" + injection + "</head><body>" +
               source +
               "</body></html>";
    }

    private static string PlainTextToHtml(string? plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
        {
            return "<p style=\"color:#7b8a9b;\">（这封邮件没有可显示的正文）</p>";
        }

        return "<div style=\"white-space:pre-wrap;\">" +
               WebUtility.HtmlEncode(plainText) +
               "</div>";
    }

    private static string DetectImageMime(byte[] bytes)
    {
        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
        {
            return "image/png";
        }

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8)
        {
            return "image/jpeg";
        }

        if (bytes.Length >= 6 &&
            bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46)
        {
            return "image/gif";
        }

        if (bytes.Length >= 12 &&
            bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
        {
            return "image/webp";
        }

        if (bytes.Length >= 2 && bytes[0] == 0x42 && bytes[1] == 0x4D)
        {
            return "image/bmp";
        }

        var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 200)).TrimStart();
        return head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) ||
               head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)
            ? "image/svg+xml"
            : "image/png";
    }

    private static void CleanupOldFiles(string folder)
    {
        try
        {
            var cutoff = DateTime.Now.AddDays(-7);
            foreach (var path in Directory.EnumerateFiles(folder, "mail-*.html"))
            {
                if (File.GetLastWriteTime(path) < cutoff)
                {
                    File.Delete(path);
                }
            }
        }
        catch
        {
            // 清理失败不影响本次预览
        }
    }

    [GeneratedRegex(
        "(?is)(\\bsrc\\s*=\\s*[\"'])cid:(?<cid>[^\"']+)([\"'])",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex InlineImageRegex();

    [GeneratedRegex("(?is)<script\\b[^>]*>.*?</script\\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptTagRegex();

    [GeneratedRegex("(?is)<meta\\b[^>]*http-equiv\\s*=\\s*[\"']?refresh[\"']?[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaRefreshRegex();

    [GeneratedRegex("(?is)<meta\\b[^>]*charset\\s*=[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex CharsetMetaRegex();

    [GeneratedRegex("(?is)<head\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex HeadOpenRegex();

    [GeneratedRegex("(?is)<body\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BodyOpenRegex();
}
