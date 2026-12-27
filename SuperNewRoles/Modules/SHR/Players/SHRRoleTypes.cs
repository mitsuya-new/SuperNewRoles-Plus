using AmongUs.GameOptions;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Impostor;
using SuperNewRoles.Roles.Crewmate;

namespace SuperNewRoles.Mode;

public static class SHRRoleTypes
{
    public static bool HasImplementedSupport(RoleId role) => role is
        RoleId.Crewmate or RoleId.Impostor or RoleId.Sheriff or RoleId.RemoteSheriff or RoleId.Jackal or RoleId.Assassin or RoleId.Marlin
        or RoleId.SelfBomber or RoleId.Samurai or RoleId.WaveCannon or RoleId.SerialKiller
        or RoleId.SideKiller or RoleId.MadKiller or RoleId.EvilGuesser or RoleId.EvilGambler or RoleId.OverKiller
        or RoleId.Penguin or RoleId.NekoKabocha or RoleId.SuicideWisher or RoleId.Doppelganger or RoleId.Camouflager
        or RoleId.EvilSpeedBooster or RoleId.Finder or RoleId.EvilScientist or RoleId.Conjurer or RoleId.EvilSeer or RoleId.Banshee or RoleId.Rocket or RoleId.Pusher or RoleId.Nun or RoleId.Pteranodon or RoleId.NiceRedRidingHood or RoleId.EvilHacker
        || SHRBatchRoleAbility.Supports(role) || SHRCrewRoleAbility.Supports(role) || SHRNeutralRoleAbility.Supports(role)
        || SHRHackerMadmateAbility.Supports(role) || role == RoleId.VampireDependent;

    internal static bool ShouldShowInSettings(RoleId role, bool shrMode)
        => !shrMode || HasImplementedSupport(role);

    internal static bool ShouldShowInSettings(RoleId role, bool shrMode, byte mapId)
        => ShouldShowInSettings(role, shrMode) && (!shrMode || IsAvailableOnMap(role, mapId));

    internal static bool IsAvailableOnMap(RoleId role, byte mapId)
        => role is RoleId.HamburgerShop or RoleId.Nun or RoleId.Pteranodon or RoleId.Sauner or RoleId.Safecracker ? mapId == (byte)MapNames.Airship
            : role == RoleId.Pusher ? SHRPusherAbility.SupportsMap(mapId)
            : true;

    public static bool IsSupported(RoleId role) => HasImplementedSupport(role);

    internal static bool IsModifierAvailable(ModifierRoleId modifier)
        => !ModeManager.IsMode(ModeId.SuperHostRoles)
            || modifier is not (ModifierRoleId.ModifierHawk or ModifierRoleId.RulerModifier
                or ModifierRoleId.JumboModifier or ModifierRoleId.ModifierHauntedWolf);

    public static RoleTypes? GetInitialRole(RoleId role) => role switch
    {
        RoleId.Assassin => RoleTypes.Impostor,
        RoleId.Marlin => RoleTypes.Crewmate,
        RoleId.RemoteSheriff => RoleTypes.Shapeshifter,
        RoleId.Chief => RoleTypes.Impostor,
        RoleId.Santa or RoleId.BlackSanta => RoleTypes.Impostor,
        RoleId.ToiletFan => RoleTypes.Engineer,
        RoleId.VentTrapper => RoleTypes.Engineer,
        RoleId.JumpDancer => RoleTypes.Engineer,
        RoleId.Technician => RoleTypes.Engineer,
        RoleId.SpeedBooster or RoleId.Lighter or RoleId.Clergy or RoleId.Moving or RoleId.NiceTeleporter or RoleId.WiseMan or RoleId.Pteranodon => RoleTypes.Engineer,
        RoleId.Doorr => RoleTypes.Phantom,
        RoleId.NiceRedRidingHood => RoleTypes.Crewmate,
        RoleId.NiceScientist => RoleTypes.Phantom,
        _ when SHRHackerMadmateAbility.Supports(role) => SHRHackerMadmateAbility.InitialRole(role),
        _ when SHRCrewRoleAbility.Supports(role) => RoleTypes.Crewmate,
        _ when SHRNeutralRoleAbility.Supports(role) => SHRNeutralRoleAbility.NativeRole(role, SHRNeutralRoleAbility.VentEnabled(role)),
        RoleId.EvilHacker => RoleTypes.Phantom,
        RoleId.Doppelganger or RoleId.EvilSpeedBooster
            or RoleId.ShiftActor or RoleId.SerialKiller => RoleTypes.Shapeshifter,
        RoleId.Banshee or RoleId.Conjurer or RoleId.Camouflager or RoleId.DoubleKiller or RoleId.EvilButtoner or RoleId.EvilDoorr
            or RoleId.EvilMoving or RoleId.EvilScientist
            or RoleId.Jammer or RoleId.Magaziner or RoleId.Nun or RoleId.Penguin
            or RoleId.Pusher or RoleId.RemoteController or RoleId.Robber or RoleId.Rocket
            or RoleId.Samurai or RoleId.SelfBomber or RoleId.SideKiller or RoleId.Teleporter
            or RoleId.WaveCannon or RoleId.Jackal or RoleId.SuicideWisher => RoleTypes.Phantom,
        RoleId.Mafia => RoleTypes.Crewmate,
        RoleId.DarkKiller or RoleId.EvilGambler or RoleId.EvilGuesser or RoleId.EvilNekomata
            or RoleId.EvilSeer or RoleId.Finder or RoleId.NekoKabocha
            or RoleId.OverKiller or RoleId.Pursuer or RoleId.VampireDependent
            or RoleId.Impostor or RoleId.Sheriff => RoleTypes.Impostor,
        RoleId.MadKiller => GetMadKillerRole(SideKiller.MadKillerCanUseVent),
        RoleId.Vampire => GetVampireRole(Vampire.VampireCreateDependents),
        _ => null,
    };

    internal static RoleTypes GetVampireRole(bool canCreateDependents)
        => canCreateDependents ? RoleTypes.Phantom : RoleTypes.Impostor;

    internal static RoleTypes GetMadKillerRole(bool canUseVent)
        => canUseVent ? RoleTypes.Engineer : RoleTypes.Crewmate;

    internal static RoleTypes GetTaskerRole(bool canKill, bool impostorSelected)
        => !canKill ? RoleTypes.Crewmate : impostorSelected ? RoleTypes.Impostor : RoleTypes.Tracker;
}
