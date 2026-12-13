using SuperNewRoles.Modules;
using Xunit;

namespace SuperNewRoles.Tests;

public class BuiltInSNRServerTests
{
    [Theory]
    [InlineData("cs.supernewroles.com", true)]
    [InlineData("https://cs.supernewroles.com", true)]
    [InlineData("https://CS.SUPERNEWROLES.COM:443/", true)]
    [InlineData("cs-useast.supernewroles.com:443", true)]
    [InlineData("https://cs-useast.supernewroles.com./", true)]
    [InlineData("cs.supernewroles.com.example.org", false)]
    [InlineData("https://cosmetics.supernewroles.com", false)]
    [InlineData("https://custom.example.org:443", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData(null, false)]
    public void OnlyTheTwoRemovedGameServersAreFiltered(string? address, bool expected)
        => Assert.Equal(expected, CustomServer.IsBuiltInSNRHost(address));
}
