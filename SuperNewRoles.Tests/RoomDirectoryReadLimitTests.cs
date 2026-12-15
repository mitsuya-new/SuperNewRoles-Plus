using SuperNewRoles.Modules;
using Xunit;

namespace SuperNewRoles.Tests;

public class RoomDirectoryReadLimitTests
{
    [Fact]
    public void AllowsThirtyAndBlocksThirtyFirst()
    {
        var limit = new RoomDirectoryReadLimit();
        for (int i = 0; i < 30; i++) Assert.True(limit.TryAcquire("https://rooms.example", 0, out _));
        Assert.False(limit.TryAcquire("https://rooms.example", 1, out int retryAfter));
        Assert.Equal(59, retryAfter);
        Assert.True(limit.TryAcquire("https://rooms.example", 60, out _));
    }

    [Fact]
    public void UsesRollingWindowRatherThanResettingAllAtFirstExpiry()
    {
        var limit = new RoomDirectoryReadLimit();
        for (int i = 0; i < 30; i++) Assert.True(limit.TryAcquire("https://rooms.example", i, out _));
        Assert.True(limit.TryAcquire("https://rooms.example", 60, out _));
        Assert.False(limit.TryAcquire("https://rooms.example", 60, out int retryAfter));
        Assert.Equal(1, retryAfter);
    }

    [Fact]
    public void OtherEndpointsHaveTheirOwnQuota()
    {
        var limit = new RoomDirectoryReadLimit();
        for (int i = 0; i < 30; i++) limit.TryAcquire("https://one.example", 1, out _);
        Assert.True(limit.TryAcquire("https://two.example", 1, out _));
    }

    [Fact]
    public void HonorsServerBackoffAndDoesNotExtendItOnBlockedAttempts()
    {
        var limit = new RoomDirectoryReadLimit();
        limit.BackOff("https://rooms.example", 10);
        Assert.False(limit.TryAcquire("https://rooms.example", 20, out int retryAfter));
        Assert.Equal(50, retryAfter);
        Assert.False(limit.TryAcquire("https://rooms.example", 69.5, out retryAfter));
        Assert.Equal(1, retryAfter);
        Assert.True(limit.TryAcquire("https://rooms.example", 70, out _));
    }
}
