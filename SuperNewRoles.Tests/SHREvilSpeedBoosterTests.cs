using SuperNewRoles.Mode;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Ability;
using Xunit;

namespace SuperNewRoles.Tests;

public class SHREvilSpeedBoosterTests
{
    [Fact]
    public void ShapeSelectionsIncludingSelfCanActivateAndCancelTheBoost()
    {
        Assert.Equal(SHRAbilityTrigger.Shapeshift | SHRAbilityTrigger.ShapeshiftSelf,
            SHRCrewBoostAbility.TriggerFor(RoleId.EvilSpeedBooster));
        Assert.Equal(SHRAbilityTrigger.Phantom | SHRAbilityTrigger.Pet, SHRCrewBoostAbility.TriggerFor(RoleId.EvilScientist));
        Assert.Equal(SHRAbilityTrigger.Pet, SHRCrewBoostAbility.TriggerFor(RoleId.SpeedBooster));
    }

    [Fact]
    public void ActiveBoostKeepsTheShapeButtonAvailableWhileTheEffectTimerStillExpiresNormally()
    {
        var timer = new SHRCrewEffectTimer();
        timer.Reset(0f, 0f);
        Assert.True(timer.Activate(0f, 5f));
        Assert.Equal(4f, timer.Remaining(1f));
        Assert.Equal(0.35f, SHRCrewBoostAbility.InputCooldownFor(RoleId.EvilSpeedBooster, timer.Active, timer.Remaining(1f)));
        Assert.False(timer.Expire(4f, 30f));
        Assert.True(timer.Expire(5f, 30f));
        Assert.Equal(30f, SHRCrewBoostAbility.InputCooldownFor(RoleId.EvilSpeedBooster, timer.Active, timer.Remaining(5f)));
    }

    [Fact]
    public void ManualCancellationStartsTheConfiguredCooldownRatherThanLeavingTheButtonReady()
    {
        var timer = new SHRCrewEffectTimer();
        timer.Activate(0f, 5f);
        timer.Reset(1f, 30f);
        Assert.False(timer.Active);
        Assert.False(timer.Activate(2f, 5f));
        Assert.Equal(30f, SHRCrewBoostAbility.InputCooldownFor(RoleId.EvilSpeedBooster, timer.Active, timer.Remaining(1f)));
        Assert.Equal(4f, SHRCrewBoostAbility.InputCooldownFor(RoleId.EvilScientist, true, 4f));
    }
}
