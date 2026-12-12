using System.Collections.Generic;
using SuperNewRoles.RequestInGame;
using Xunit;

namespace SuperNewRoles.Tests;

public class RequestInGameManagerTests
{
    [Fact]
    public void DisabledFormsDoNotCreateTokensOrReportNotifications()
    {
        Assert.False(RequestInGameManager.Available);
        int tokenCallbacks = 0;
        Assert.False(RequestInGameManager.GetOrCreateToken(token =>
        {
            tokenCallbacks++;
            Assert.Null(token);
        }, createIfMissing: true).MoveNext());
        Assert.Equal(1, tokenCallbacks);
        int notifications = 0;
        Assert.False(RequestInGameManager.hasNotifications(unread =>
        {
            notifications++;
            Assert.False(unread);
        }).MoveNext());
        Assert.Equal(1, notifications);
    }

    [Fact]
    public void DisabledMailboxCompletesWithEmptyResults()
    {
        int callbacks = 0;
        Assert.False(RequestInGameManager.GetThreads(threads =>
        {
            callbacks++;
            Assert.Empty(threads);
        }).MoveNext());
        Assert.False(RequestInGameManager.GetMessages(null, messages =>
        {
            callbacks++;
            Assert.Empty(messages);
        }).MoveNext());
        Assert.Equal(2, callbacks);
    }

    [Fact]
    public void DirectSendCallsRejectRequestsWithoutModifyingOrUploadingData()
    {
        var data = new Dictionary<string, string> { ["local"] = "keep" };
        int rejected = 0;
        bool progress = false;
        Assert.False(RequestInGameManager.SendReport("body", "title", "Bug", data, success =>
        {
            rejected++;
            Assert.False(success);
        }, _ => progress = true).MoveNext());
        Assert.False(RequestInGameManager.SendMessage(null, null, success =>
        {
            rejected++;
            Assert.False(success);
        }).MoveNext());
        Assert.Equal(2, rejected);
        Assert.False(progress);
        Assert.Single(data);
        Assert.Equal("keep", data["local"]);
    }
}