using SuperNewRoles.Patches;
using Xunit;

namespace SuperNewRoles.Tests;

public class SHRModCosmeticsBlockTests
{
    [Theory]
    [InlineData(RpcCalls.SetHatStr)]
    [InlineData(RpcCalls.SetVisorStr)]
    [InlineData(RpcCalls.SetSkinStr)]
    [InlineData(RpcCalls.SetPetStr)]
    [InlineData(RpcCalls.SetNamePlateStr)]
    public void HostDropsOnlyModdedGuestProductsForEachCosmeticRpc(RpcCalls call)
    {
        Assert.True(SHRModCosmeticsBlockPatch.ShouldBlock(true, false, (byte)call, "Modded_package_item"));
        Assert.False(SHRModCosmeticsBlockPatch.ShouldBlock(true, false, (byte)call, "vanilla_item"));
        Assert.False(SHRModCosmeticsBlockPatch.ShouldBlock(true, false, (byte)call, ""));
        Assert.False(SHRModCosmeticsBlockPatch.ShouldBlock(true, true, (byte)call, "Modded_package_item"));
        Assert.False(SHRModCosmeticsBlockPatch.ShouldBlock(false, false, (byte)call, "Modded_package_item"));
    }

    [Theory]
    [InlineData(RpcCalls.SendChat)]
    [InlineData(RpcCalls.MurderPlayer)]
    [InlineData(RpcCalls.SetName)]
    [InlineData(RpcCalls.SetColor)]
    public void OtherRpcPayloadsAreNeverTreatedAsCosmeticChanges(RpcCalls call)
        => Assert.False(SHRModCosmeticsBlockPatch.ShouldBlock(true, false, (byte)call, "Modded_package_item"));
}
