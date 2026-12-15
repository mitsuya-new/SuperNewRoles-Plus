using AmongUs.GameOptions;
using SuperNewRoles.Mode;
using SuperNewRoles.Roles;
using Xunit;
using System.Collections.Generic;
using UnityEngine;

namespace SuperNewRoles.Tests;

public class SHRWellBehaverTests
{
    [Theory]
    [InlineData(1, 1, true, false)]
    [InlineData(1, 0, true, true)]
    [InlineData(0, 1, true, true)]
    [InlineData(1, 2, false, false)]
    public void CarrierExcludesRoleOwnerRatherThanHost(byte owner, byte candidate, bool alive, bool expected)
        => Assert.Equal(expected, SHRWellBehaverAbility.CanCarry(owner, candidate, alive));

    [Theory]
    [InlineData(false, RoleId.WellBehaver, true)]
    [InlineData(false, RoleId.Crewmate, false)]
    [InlineData(true, RoleId.Crewmate, true)]
    [InlineData(true, RoleId.WellBehaver, true)]
    public void PrivateTrashRemainsVisibleToAllWellBehavers(bool publicTrash, RoleId viewerRole, bool expected)
        => Assert.Equal(expected, SHRWellBehaverAbility.Visible(publicTrash, viewerRole));

    [Fact]
    public void WellBehaverIsAvailableOnlyOutsideSHR()
    {
        Assert.False(SHRRoleTypes.IsSupported(RoleId.WellBehaver));
        Assert.Null(SHRRoleTypes.GetInitialRole(RoleId.WellBehaver));
        Assert.False(SHRRoleTypes.ShouldShowInSettings(RoleId.WellBehaver, shrMode: true));
        Assert.True(SHRRoleTypes.ShouldShowInSettings(RoleId.WellBehaver, shrMode: false));
    }

    [Fact]
    public void NativeGarbageNameHasTwoBreaksAndBodyUsesErrorColor()
    {
        Assert.Equal("<br><br>ゴミ", SHRBeaconDummy.FormatName("ゴミ"));
        Assert.Equal(255, SHRWellBehaverAbility.GarbageBodyColor);
    }

    [Fact]
    public void StackedTrashUsesDistinctNearbyPositionsWithPointTwoSpacing()
    {
        var positions = new HashSet<(int X, int Y)>();
        var previous = SHRWellBehaverAbility.PlacementOffset(0);
        for (int index = 0; index < 100; index++)
        {
            var offset = SHRWellBehaverAbility.PlacementOffset(index);
            Assert.True(positions.Add(((int)System.Math.Round(offset.X * 5f), (int)System.Math.Round(offset.Y * 5f))));
            if (index > 0) Assert.Equal(0.2, System.Math.Sqrt(System.Math.Pow(offset.X - previous.X, 2) + System.Math.Pow(offset.Y - previous.Y, 2)), 5);
            previous = offset;
        }
    }
}
