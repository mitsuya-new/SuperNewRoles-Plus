using SuperNewRoles.Mode;
using SuperNewRoles.Roles;
using Xunit;

namespace SuperNewRoles.Tests;

public class SHRPetsTests
{
    [Fact]
    public void RepeatedUpdatesReadManagedPetSnapshotInsteadOfNativeOutfit()
    {
        var cache = new SHRPetValueCache();
        int reads = 0;
        Assert.Equal("pet_Hamster", cache.GetOrInitialize(10, () => { reads++; return "pet_Hamster"; }));
        for (int frame = 0; frame < 1200; frame++)
            Assert.Equal("pet_Hamster", cache.GetOrInitialize(10, () => throw new System.InvalidOperationException("Native outfit is no longer safe to read")));
        Assert.Equal(1, reads);
    }

    [Fact]
    public void ExplicitPetChangesAndNewLobbyReplaceCachedValues()
    {
        var cache = new SHRPetValueCache();
        cache.Record(10, "pet_Hamster");
        cache.Record(11, "pet_test");
        cache.Record(10, "pet_Dog");
        Assert.Equal("pet_Dog", cache.Get(10));
        Assert.Equal("pet_test", cache.Get(11));
        cache.Clear();
        Assert.Equal("", cache.Get(10));
        Assert.Equal("pet_new", cache.GetOrInitialize(10, () => "pet_new"));
        cache.Record(10, null);
        Assert.Equal("", cache.Get(10));
    }

    [Fact]
    public void RepeatedPlayerDataUpdatesDoNotRepeatTheSamePetRpc()
    {
        var cache = new SHRPetViewCache();
        Assert.True(cache.NeedsUpdate(10, 20, ""));
        cache.Record(10, 20, "");
        for (int frame = 0; frame < 1200; frame++) Assert.False(cache.NeedsUpdate(10, 20, ""));
        Assert.True(cache.NeedsUpdate(10, 20, "pet_test"));
        cache.Record(10, 20, "pet_test");
        Assert.False(cache.NeedsUpdate(10, 20, "pet_test"));
    }

    [Fact]
    public void ChangedPetsAndNewPlayersResyncWithoutInvalidatingOtherSubjects()
    {
        var cache = new SHRPetViewCache();
        cache.Record(10, 20, "");
        cache.Record(10, 21, "");
        cache.Record(11, 20, "pet_test");
        cache.Invalidate(10);
        Assert.True(cache.NeedsUpdate(10, 20, ""));
        Assert.True(cache.NeedsUpdate(10, 21, ""));
        Assert.False(cache.NeedsUpdate(11, 20, "pet_test"));
        Assert.True(cache.NeedsUpdate(11, 22, ""));
        cache.Clear();
        Assert.True(cache.NeedsUpdate(11, 20, "pet_test"));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("pet_EmptyPet", true)]
    [InlineData("pet_EnmptyPet", true)]
    [InlineData("pet_empty", true)]
    [InlineData("pet_none", true)]
    [InlineData("none", true)]
    [InlineData("pet_test", false)]
    [InlineData("pet_Hamster", false)]
    [InlineData("custom_pet", false)]
    public void OnlyPlayersWithoutAnEquippedPetReceiveTheDefault(string? pet, bool grant)
        => Assert.Equal(grant, SHRPets.NeedsPet(pet));

    [Theory]
    [InlineData(true, "pet_test", "pet_test")]
    [InlineData(true, "pet_Hamster", "pet_Hamster")]
    [InlineData(false, "pet_test", "")]
    [InlineData(false, "pet_Hamster", "")]
    [InlineData(true, null, "")]
    public void PetsRemainVisibleOnlyToTheirOwner(bool self, string? pet, string expected)
        => Assert.Equal(expected, SHRPets.PetForViewer(self, pet));

    [Fact]
    public void NiceButtonerUsesCrewmateWithoutImpostorControls()
    {
        Assert.Equal(AmongUs.GameOptions.RoleTypes.Crewmate, SHRRoleTypes.GetInitialRole(RoleId.NiceButtoner));
        Assert.False(SHRCrewRoleAbility.HasCrewImpostorControls(RoleId.NiceButtoner));
    }
}
