using System.Collections.Concurrent;
using Avalonia.Media.Imaging;

namespace MailIsland.Services;

/// <summary>远程正文图片加载器：限制大小与超时，失败时静默跳过。</summary>
public static class RemoteImageLoader
{
    private const long MaxBytes = 5 * 1024 * 1024;
    private const int MaxCacheEntries = 64;

    private static readonly ConcurrentDictionary<string, Task<byte[]?>> Cache = new();

    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(10),
    };

    static RemoteImageLoader()
    {
        Client.DefaultRequestHeaders.UserAgent.ParseAdd("MailIsland/1.0");
    }

    /// <summary>下载并解码图片；超过大小限制或请求失败时返回 null。</summary>
    public static async Task<Bitmap?> LoadAsync(Uri uri)
    {
        var bytes = await LoadBytesAsync(uri).ConfigureAwait(false);
        if (bytes is not { Length: > 0 }) return null;

        using var stream = new MemoryStream(bytes);
        return new Bitmap(stream);
    }

    /// <summary>下载图片字节并缓存，避免重复构建正文时反复请求同一张图。</summary>
    public static Task<byte[]?> LoadBytesAsync(Uri uri)
    {
        if (Cache.Count > MaxCacheEntries) Cache.Clear();
        return Cache.GetOrAdd(uri.AbsoluteUri, _ => DownloadAsync(uri));
    }

    private static async Task<byte[]?> DownloadAsync(Uri uri)
    {
        try
        {
            using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            if (response.Content.Headers.ContentLength is > MaxBytes) return null;

            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            long total = 0;
            int read;

            while ((read = await stream.ReadAsync(chunk).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > MaxBytes) return null;

                await buffer.WriteAsync(chunk.AsMemory(0, read)).ConfigureAwait(false);
            }

            return buffer.ToArray();
        }
        catch
        {
            return null;
        }
    }
}
