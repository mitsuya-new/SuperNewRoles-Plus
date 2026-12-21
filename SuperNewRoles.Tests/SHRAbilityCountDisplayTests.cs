using SuperNewRoles.Mode;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.Impostor;
using SuperNewRoles.Roles.Crewmate;
using SuperNewRoles.Roles.Modifiers;
using Xunit;

namespace SuperNewRoles.Tests;

public class SHRAbilityCountDisplayTests
{
    [Fact]
    public void CountColorsComeFromTheRoleOrModifierThatGrantedEachAbility()
    {
        var roleParent = new AbilityParentRole(null, RemoteSheriff.Instance);
        var modifierParent = new AbilityParentModifier(null, ModifierGuesser.Instance);
        Assert.Same(RemoteSheriff.Instance, SHRAbilityCountDisplay.Owner(roleParent));
        Assert.Same(ModifierGuesser.Instance, SHRAbilityCountDisplay.Owner(modifierParent));
        var guesser = new GuesserAbility(3, 1, false, false);
        typeof(AbilityBase).GetProperty(nameof(AbilityBase.Parent))!.SetValue(guesser, modifierParent);
        Assert.Same(ModifierGuesser.Instance, SHRAbilityCountDisplay.Owner(new AbilityParentAbility(guesser)));
        Assert.Null(SHRAbilityCountDisplay.Owner(null));
    }

    [Fact]
    public void FormattingPreservesZeroAndIndependentCountersButOmitsUnlimitedCounters()
    {
        Assert.Equal("", SHRAbilityCountDisplay.Format([]));
        Assert.Equal("", SHRAbilityCountDisplay.Format([-1]));
        Assert.Equal(" (0)", SHRAbilityCountDisplay.Format([0]));
        Assert.Equal(" (10)", SHRAbilityCountDisplay.Format([10]));
        Assert.Equal(" (3) (1)", SHRAbilityCountDisplay.Format([3, 1]));
        Assert.Equal(" (2) (2) (0)", SHRAbilityCountDisplay.Format([-1, 2, 2, 0]));
    }

    [Fact]
    public void HiddenShieldAndUnlimitedAbilitiesAreNotMistakenForZeroUses()
    {
        Assert.Null(SHRAbilityCountDisplay.Remaining(new StuntmanAbility(3)));
        Assert.Null(SHRAbilityCountDisplay.Remaining(new JumpDancerAbility(10f, false)));
        Assert.Null(SHRAbilityCountDisplay.Remaining(new DoubleKillerAbility(new(null))));
        Assert.Equal(2, SHRAbilityCountDisplay.Remaining(new DoubleKillerAbility(new(2))));
        Assert.Equal(0, SHRAbilityCountDisplay.Remaining(new ButtonerAbility(new(10f, 3), null) { Count = 0 }));
    }

    [Fact]
    public void ReviveCountTracksTheSharedAbilityCount()
    {
        var hood = new NiceRedRidingHoodReviveAbility(3, true);
        Assert.Equal(3, SHRAbilityCountDisplay.Remaining(hood));
        hood.Count = 1;
        Assert.Equal(1, hood.RemainingReviveCount);
        Assert.Equal(1, SHRAbilityCountDisplay.Remaining(hood));
        hood.Count = 0;
        Assert.Equal(0, SHRAbilityCountDisplay.Remaining(hood));
    }
}
