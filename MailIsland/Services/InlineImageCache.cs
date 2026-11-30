using System.Collections.Concurrent;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;

namespace MailIsland.Services;

/// <summary>正文内嵌图片缓存：同一张图只下载一次，并限制并发连接数。</summary>
public sealed class InlineImageCache(MailIslandConfigHandler config, IMailClientService mail)
{
    private readonly ConcurrentDictionary<string, Task<byte[]?>> _cache = new();
    private readonly SemaphoreSlim _gate = new(initialCount: 2, maxCount: 2);

    /// <summary>按“账号 + 邮件 UID + 部件路径”缓存内嵌图片，失败时返回 null。</summary>
    public Task<byte[]?> GetAsync(
        MailAccountSettings account, uint uid, string partSpecifier, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(account.EncryptedPassword)) return Task.FromResult<byte[]?>(null);

        var key = $"{account.Id}:{uid}:{partSpecifier}";
        return _cache.GetOrAdd(key, _ => LoadAsync(key, account, uid, partSpecifier, ct));
    }

    /// <summary>账号切换时清空，避免不同账号的数据混在一起。</summary>
    public void Clear() => _cache.Clear();

    private async Task<byte[]?> LoadAsync(
        string key, MailAccountSettings account, uint uid, string partSpecifier, CancellationToken ct)
    {
        try
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _cache.TryRemove(key, out _);
            return null;
        }

        try
        {
            var password = config.Protector.Decrypt(account.EncryptedPassword);
            return await mail.DownloadAttachmentAsync(account, password, uid, partSpecifier, ct)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _cache.TryRemove(key, out _);
            return null;
        }
        catch
        {
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }
}
