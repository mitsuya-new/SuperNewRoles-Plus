using SuperNewRoles.CustomCosmetics;
using SuperNewRoles.Modules;
using SuperNewRoles.Modules.Compatibility;
using Xunit;

namespace SuperNewRoles.Tests;

public class CustomCosmeticsRpcTests
{
    [Theory]
    [InlineData("Modded_package_hat", "hat_NoHat", "hat_NoHat")]
    [InlineData("Modded_package_visor", "visor_EmptyVisor", "visor_EmptyVisor")]
    [InlineData("hat_Crewmate", "hat_NoHat", "hat_Crewmate")]
    [InlineData("visor_Sunglasses", "visor_EmptyVisor", "visor_Sunglasses")]
    [InlineData("", "hat_NoHat", "")]
    [InlineData(null, "hat_NoHat", null)]
    public void StandardOutfitPacketsExcludeModOnlyProductIdsAndPreserveVanillaIds(string? id, string empty, string? expected)
        => Assert.Equal(expected, CustomCosmeticsRpc.WireId(id!, empty));

    [Fact]
    public void CosmeticSyncReusesTheRpcRecognizedByOfficialClients()
    {
        var method = typeof(PlayerControlRpcExtensions).GetMethod(nameof(PlayerControlRpcExtensions.RpcCustomSetCosmetics));
        var profile = SNRProtocolCompatibility.LoadProfile("3.3.0.5");
        Assert.Equal(CustomRPCManager.GetStableMethodSignature(method!),
            profile.RpcMethods[CustomRPCManager.GetDeterministicRpcId(method!)]);
    }
}
