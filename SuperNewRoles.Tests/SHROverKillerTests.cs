using AmongUs.GameOptions;
using System.Collections.Generic;
using SuperNewRoles.Mode;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Ability;
using Xunit;

namespace SuperNewRoles.Tests;

public class SHROverKillerTests
{
    [Theory]
    [InlineData(1, 0.2f)]
    [InlineData(4, 0.05f)]
    [InlineData(14, 0.025f)]
    public void ExtraBodiesArePacedFromTheActualSpawnTime(int viewers, float interval)
    {
        Assert.Equal(10f + interval, SHRNativeCorpseBatch.NextSpawnTime(10f, viewers), 5);
        Assert.Equal(15f + interval, SHRNativeCorpseBatch.NextSpawnTime(15f, viewers), 5);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(14)]
    public void EachProxyPrimesDataThenPositionsAndCreatesExactlyOneCorpse(int victimId)
    {
        var operations = new List<string>();
        var murders = new List<MurderResultFlags>();
        SHRNativeCorpseBatch.WriteGeneration((byte)victimId,
            id => operations.Add($"identity:{id}"), () => operations.Add("position"), flags =>
            {
                murders.Add(flags);
                operations.Add(flags.HasFlag(MurderResultFlags.Succeeded) ? "corpse" : "prime");
            });
        Assert.Equal(new[] { $"identity:{victimId}", "prime", "position", "corpse", "identity:254" }, operations);
        Assert.Equal(new[] { MurderResultFlags.FailedError, MurderResultFlags.DecisionByHost | MurderResultFlags.Succeeded }, murders);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(10, 9)]
    [InlineData(60, 59)]
    [InlineData(0, 0)]
    [InlineData(int.MinValue, 0)]
    public void AdditionalBodiesExcludeTheOriginalCorpse(int configured, int expected)
        => Assert.Equal(expected, SHRNativeCorpseBatch.AdditionalBodies(configured));

    [Theory]
    [InlineData(true, true, true, false, true)]
    [InlineData(false, true, true, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, true, true, true, false)]
    public void PrivateCorpseGenerationRequiresAnActualDeathAndActiveTaskPhase(bool vanilla, bool dead, bool playing, bool meeting, bool expected)
        => Assert.Equal(expected, SHRNativeCorpseBatch.CanGenerate(vanilla, dead, playing, meeting));

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, false, true, true)]
    [InlineData(false, true, false, false)]
    public void HostOwnsSHRBodyCountsWhileNormalModeKeepsOwnerAuthority(bool shr, bool host, bool owner, bool expected)
        => Assert.Equal(expected, SHRNativeCorpseBatch.IsAuthority(shr, host, owner));

    [Fact]
    public void RegisteredOverKillerUsesImpostorControlsAndCanBeGivenByBlackSanta()
    {
        Assert.True(SHRRoleTypes.HasImplementedSupport(RoleId.OverKiller));
        Assert.Equal(RoleTypes.Impostor, SHRRoleTypes.GetInitialRole(RoleId.OverKiller));
        Assert.Equal(new[] { RoleId.OverKiller }, SantaAbility.BuildTickets(new[] { (RoleId.OverKiller, 5) }, true));
        Assert.False(SantaAbility.IsUnavailableSHROption("BlackSantaOverKillerPercentage"));
    }
}
