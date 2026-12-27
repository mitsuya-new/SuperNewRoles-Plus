using SuperNewRoles.RequestInGame;
using Xunit;

namespace SuperNewRoles.Tests;

public class RequestInGameManagerTests
{
    [Theory]
    [InlineData("short", "Title", "Bug")]
    [InlineData("A valid description", "x", "Bug")]
    [InlineData("A valid description", "Title", "Unknown")]
    public void InvalidReportIsRejectedBeforeNetworkAccess(string description, string title, string category)
    {
        bool? result = null;
        Assert.False(RequestInGameManager.SendReport(description, title, category, ok => result = ok).MoveNext());
        Assert.False(result);
    }

    [Fact]
    public void ReplyRequiresAThreadId()
    {
        bool? result = null;
        Assert.False(RequestInGameManager.SendMessage(null, "reply", ok => result = ok).MoveNext());
        Assert.False(result);
    }
}
