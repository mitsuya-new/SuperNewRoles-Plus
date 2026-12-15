using System;
using SuperNewRoles.Modules;
using Xunit;

namespace SuperNewRoles.Tests;

public class RoomDirectoryProtocolTests
{
    [Theory]
    [InlineData("https://rooms.example/", "https://rooms.example")]
    [InlineData(" https://rooms.example ", "https://rooms.example")]
    [InlineData("https://rooms.example:8443", "https://rooms.example:8443")]
    [InlineData("http://rooms.example", null)]
    [InlineData("https://user:pass@rooms.example", null)]
    [InlineData("https://rooms.example/path", null)]
    [InlineData("https://rooms.example/?key=secret", null)]
    [InlineData("https://rooms.example/#fragment", null)]
    public void ValidatesEndpoint(string input, string? expected) => Assert.Equal(expected, RoomDirectoryProtocol.Endpoint(input));

    private const string Room = """
        {"title":"テスト部屋","region":"Asia","matchmaker":"","players":2,"maxPlayers":15,"gameId":-123456789,"port":443,"mapId":4,"modVersion":"3.3.0.6α","mode":"SuperHostRoles"}
        """;

    [Fact]
    public void PreservesSignedCodeAndMetadata()
    {
        var row = Assert.Single(RoomDirectoryProtocol.Parse("{\"rooms\":[" + Room + "]}"));
        Assert.Equal(-123456789, row.GameId);
        Assert.Equal("テスト部屋", row.Title);
        Assert.Equal("3.3.0.6α", row.ModVersion);
    }

    [Theory]
    [InlineData("テスト部屋", "<size=0>hidden")]
    [InlineData("\"players\":2", "\"players\":16")]
    [InlineData("\"gameId\":-123456789", "\"gameId\":0")]
    [InlineData("\"port\":443", "\"port\":65536")]
    [InlineData("\"region\":\"Asia\"", "\"region\":\"Unknown\"")]
    public void DropsInvalidRowsWithoutHidingValidRooms(string from, string to)
    {
        var rows = RoomDirectoryProtocol.Parse("{\"rooms\":[" + Room.Replace(from, to) + "," + Room + "]}");
        Assert.Single(rows);
    }

    [Fact]
    public void RejectsInvalidResponseShape() => Assert.Throws<FormatException>(() => RoomDirectoryProtocol.Parse("{\"rooms\":{}}"));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(12, 3)]
    [InlineData(150, 200)]
    public void ReadsRoomCounts(int available, int started)
    {
        Assert.Equal((available, started), RoomDirectoryProtocol.ParseSummary($"{{\"publicRooms\":{available},\"startedRooms\":{started}}}"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"publicRooms\":-1,\"startedRooms\":0}")]
    [InlineData("{\"publicRooms\":1,\"startedRooms\":null}")]
    [InlineData("{\"publicRooms\":1.5,\"startedRooms\":0}")]
    public void RejectsInvalidCounts(string json) => Assert.Throws<FormatException>(() => RoomDirectoryProtocol.ParseSummary(json));

    [Fact]
    public void DoesNotOfferStartedRooms()
    {
        var started = Room.Replace("\"title\":", "\"state\":\"Started\",\"title\":");
        Assert.Single(RoomDirectoryProtocol.Parse("{\"rooms\":[" + started + "," + Room + "]}"));
    }

    [Fact]
    public void ReadsCountsFromRoomListEvenWhenItExceedsFourKilobytes()
    {
        string json = "{\"rooms\":[\"" + new string('a', 5000) + "\"],\"publicRooms\":12,\"startedRooms\":3}";
        Assert.Equal((12, 3), RoomDirectoryProtocol.ParseSummary(json));
    }

    [Fact]
    public void CarriesServerExpiryWithoutDependingOnClientWallClock()
    {
        var timed = Room.Replace("\"title\":", "\"expiresAt\":1030,\"title\":");
        var room = Assert.Single(RoomDirectoryProtocol.Parse("{\"serverTime\":1000,\"rooms\":[" + timed + "]}"));
        Assert.Equal(30, room.RemainingSeconds);
        Assert.False(room.IsExpired(29.9));
        Assert.True(room.IsExpired(30));
    }

    [Theory]
    [InlineData(999)]
    [InlineData(1000)]
    public void RejectsRoomsAlreadyExpiredAtTheServer(int expiry)
    {
        var timed = Room.Replace("\"title\":", $"\"expiresAt\":{expiry},\"title\":");
        Assert.Empty(RoomDirectoryProtocol.Parse("{\"serverTime\":1000,\"rooms\":[" + timed + "]}"));
    }

    [Fact]
    public void LegacyResponsesAlsoHaveBoundedCacheLifetime()
    {
        var room = Assert.Single(RoomDirectoryProtocol.Parse("{\"rooms\":[" + Room + "]}"));
        Assert.Equal(180, room.RemainingSeconds);
        Assert.True(room.IsExpired(180));
    }

    [Fact]
    public void BoundsExcessiveServerExpiry()
    {
        var timed = Room.Replace("\"title\":", "\"expiresAt\":9223372036854775807,\"title\":");
        var room = Assert.Single(RoomDirectoryProtocol.Parse("{\"serverTime\":1000,\"rooms\":[" + timed + "]}"));
        Assert.Equal(180, room.RemainingSeconds);
    }
}
