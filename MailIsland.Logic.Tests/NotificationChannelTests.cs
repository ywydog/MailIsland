using MailIsland.Logic.Config;
using MailIsland.Logic.Shared;
using Xunit;

namespace MailIsland.Logic.Tests;

public class NotificationChannelTests
{
    [Fact]
    public void GetNotificationChannels_DefaultsToClassIsland()
    {
        var config = new MailIslandConfigData();

        var channels = config.GetNotificationChannels();

        Assert.Equal(new[] { NotificationChannelKind.ClassIsland }, channels);
    }

    [Fact]
    public void Normalize_MigratesLegacySingleChannel()
    {
        var config = new MailIslandConfigData
        {
            NotificationChannel = NotificationChannelKind.WindowsToast,
        };

        var changed = config.NormalizeNotificationChannels();

        Assert.True(changed);
        Assert.Equal(new[] { NotificationChannelKind.WindowsToast }, config.NotificationChannels);
        Assert.Equal(NotificationChannelKind.WindowsToast, config.NotificationChannel);
    }

    [Fact]
    public void Normalize_DeduplicatesAndKeepsAllSelectedChannels()
    {
        var config = new MailIslandConfigData
        {
            NotificationChannels =
            [
                NotificationChannelKind.ClassIsland,
                NotificationChannelKind.WindowsToast,
                NotificationChannelKind.WindowsToast,
            ],
        };

        var changed = config.NormalizeNotificationChannels();

        Assert.True(changed);
        Assert.Equal(
            new[] { NotificationChannelKind.ClassIsland, NotificationChannelKind.WindowsToast },
            config.NotificationChannels);
        Assert.Equal(NotificationChannelKind.ClassIsland, config.NotificationChannel);
    }

    [Fact]
    public void Normalize_DoesNotChangeStableMultiChannelConfig()
    {
        var config = new MailIslandConfigData
        {
            NotificationChannels =
            [
                NotificationChannelKind.ClassIsland,
                NotificationChannelKind.MessageWindow,
            ],
        };

        Assert.False(config.NormalizeNotificationChannels());
        Assert.False(config.NormalizeNotificationChannels());
    }
}
