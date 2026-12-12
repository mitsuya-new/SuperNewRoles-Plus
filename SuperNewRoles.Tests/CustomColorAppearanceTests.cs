using SuperNewRoles.CustomCosmetics;
using SuperNewRoles.Modules;
using SuperNewRoles.Modules.Compatibility;
using Xunit;

namespace SuperNewRoles.Tests;

public class CustomColorAppearanceTests
{
    [Fact]
    public void LobbyPollingSendsOnlyChangedColorsToEachConnection()
    {
        var cache = new CustomColorSyncCache();
        Assert.True(cache.NeedsUpdate(10, 20, 30));
        cache.Record(10, 20, 30);
        for (int i = 0; i < 1200; i++) Assert.False(cache.NeedsUpdate(10, 20, 30));
        Assert.True(cache.NeedsUpdate(10, 20, 31));
        Assert.True(cache.NeedsUpdate(10, 20, -1));
        Assert.True(cache.NeedsUpdate(10, 21, 30));
        Assert.True(cache.NeedsUpdate(11, 20, 30));
        cache.Clear();
        Assert.True(cache.NeedsUpdate(10, 20, 30));
    }

    [Fact]
    public void EveryByteColorRequestStaysInsideTheVanillaPaletteOnTheWire()
    {
        for (int fallback = -1; fallback <= 255; fallback++)
            for (int request = 0; request <= 255; request++)
            {
                int result = CustomColorAppearance.NormalizeWireColor(request, fallback, 18);
                Assert.InRange(result, 0, 17);
                if (request < 18) Assert.Equal(request, result);
                else if (fallback is >= 0 and < 18) Assert.Equal(fallback, result);
            }
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(17, false)]
    [InlineData(18, true)]
    [InlineData(71, true)]
    [InlineData(72, false)]
    [InlineData(255, false)]
    public void AppearanceSelectionRejectsNativeAndUnavailableColorIds(int color, bool expected)
        => Assert.Equal(expected, CustomColorAppearance.IsAppearance(color, 18, 72));

    [Fact]
    public void AppearanceRpcDoesNotReplaceAnyOfficialSNRRpc()
    {
        var method = typeof(CustomColorAppearance).GetMethod(nameof(CustomColorAppearance.RpcSetAppearance))!;
        var profile = SNRProtocolCompatibility.LoadProfile("3.3.0.6");
        Assert.DoesNotContain(CustomRPCManager.GetDeterministicRpcId(method), profile.RpcMethods.Keys);
    }
}
