using System;
using SuperNewRoles.API;
using SuperNewRoles.API.Handlers;
using Xunit;

namespace SuperNewRoles.Tests;

public class DirectConnectTests
{
    [Theory]
    [InlineData("https://mitsuya-new.github.io", true)]
    [InlineData("https://MITSUYA-NEW.github.io", true)]
    [InlineData("https://joinroom.supernewroles.com", false)]
    [InlineData("https://mitsuya-new.github.io.evil.example", false)]
    [InlineData("http://mitsuya-new.github.io", false)]
    [InlineData("https://mitsuya-new.github.io:444", false)]
    [InlineData("null", false)]
    [InlineData(null, false)]
    public void OnlyTheConfiguredPageOriginCanRequestJoining(string? origin, bool expected)
        => Assert.Equal(expected, ApiServerManager.IsAllowedOrigin(origin));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvitationsOpenThePublishedProjectPageInsteadOfTheLocalApiPath(bool debug)
    {
        string value = JoinRoomURLGenerator.GenerateJoinRoomURL("127.0.0.1", "22023",
            JoinRoomURLGenerator.ServerType.Asia, 123456, debugMode: debug);
        var url = new Uri(value);
        Assert.Equal("https", url.Scheme);
        Assert.Equal("mitsuya-new.github.io", url.Host);
        Assert.Equal("/SuperNewRoles-Plus/", url.AbsolutePath);
        Assert.Contains("serverIP=", url.Query);
        Assert.Contains("gameID=", url.Query);
        Assert.DoesNotContain("supernewroles.com", value);
    }
}
