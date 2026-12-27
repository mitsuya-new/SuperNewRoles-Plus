using AmongUs.GameOptions;
using System.Linq;
using HarmonyLib;
using Hazel;
using SuperNewRoles.Events.PCEvents;
using SuperNewRoles.Events;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.Neutral;

namespace SuperNewRoles.Mode;

public sealed class SHRNeutralRoleAbility : AbilityBase
{
    private float nextOptions;
    private float lastLight = float.NaN;
    private bool lastVision;
    private RoleTypes? lastControls;
    internal string Status
    {
        get
        {
            if (Player.IsAlive() && Player.Role == RoleId.Moira) return SHRMoiraVotes.Status(Player);
            if (!Player.IsAlive() || MeetingHud.Instance != null) return "";
            if (Player.GetAbility<SaunerAbility>() is { } sauner) return "\n" + sauner.SHRStatus;
            if (Player.GetAbility<HitmanAbility>() is { } hitman) return "\n" + hitman.SHRStatus;
            if (Player.GetAbility<LoversBreakerAbility>() is { } breaker) return breaker.SHRStatus;
            if (Player.GetAbility<PavlovsDogAbility>() is { } dog) return dog.SHRStatus;
            if (Player.GetAbility<BulletAbility>() is { } bullet) return bullet.SHRStatus;
            if (Player.GetAbility<SHRWaveCannonJackalAbility>() is { SidekickRemaining: > 0f } cannonJackal
                && Player.GetAbility<JackalAbility>()?.CreatedSidekick == false)
                return $" ({UnityEngine.Mathf.CeilToInt(cannonJackal.SidekickRemaining)}s)";
            string eaten = Player.GetAbility<EatDeadBodyAbility>()?.SHRStatus ?? "";
            if (Player.GetAbility<DeadBodyArrowsAbility>() is not { ShowArrows: true } arrows) return eaten;
            string text = string.Concat(UnityEngine.Object.FindObjectsOfType<DeadBody>().Where(DeadBodyArrowsAbility.IsTrackableDeadBody)
                .GroupBy(body => body.ParentId).Select(group => group.First()).Select(body => ModHelpers.Cs(arrows.ResolveDeadBodyArrowColor(body),
                    SHRBatchRoleAbility.DirectionArrow(body.transform.position.x - Player.transform.position.x, body.transform.position.y - Player.transform.position.y))));
            return eaten + (text.Length == 0 ? "" : "\n" + text);
        }
    }
    internal static bool Supports(RoleId role) => role is RoleId.Opportunist or RoleId.God or RoleId.Workperson or RoleId.Tuna or RoleId.Teruteru or RoleId.Amnesiac or RoleId.Sauner or RoleId.Hitman or RoleId.LoversBreaker or RoleId.Spelunker or RoleId.Jackal or RoleId.Sidekick or RoleId.JackalFriends or RoleId.PavlovsDog or RoleId.BlackHatHacker or RoleId.Moira or RoleId.SchrodingersCat
        || role is RoleId.TheThreeLittlePigs or RoleId.TheFirstLittlePig or RoleId.TheSecondLittlePig or RoleId.TheThirdLittlePig or RoleId.Safecracker or RoleId.Vulture
            or RoleId.WaveCannonJackal or RoleId.SidekickWaveCannon or RoleId.Bullet
        || role == RoleId.Neet || SHRNeutralActionAbility.Supports(role) || SHRShamanAbility.Supports(role);
    internal static bool UsesImpostorControls(RoleId role) => role is RoleId.Hitman or RoleId.LoversBreaker or RoleId.Jackal or RoleId.PavlovsDog or RoleId.BlackHatHacker or RoleId.WaveCannonJackal or RoleId.OrientalShaman or RoleId.ShermansServant || SHRNeutralActionAbility.Supports(role);
    internal static bool VentEnabled(RoleId role) => role switch
    {
        RoleId.Workperson => Workperson.WorkpersonCanUseVent,
        RoleId.Tuna => Tuna.TunaCanUseVent,
        RoleId.Teruteru => Teruteru.TeruteruCanUseVent,
        RoleId.Hitman => Hitman.HitmanCanUseVent,
        RoleId.Arsonist => Arsonist.ArsonistCanUseVent,
        RoleId.Jackal or RoleId.Sidekick => Jackal.JackalCanUseVent,
        RoleId.JackalFriends => JackalFriends.JackalFriendsCanUseVent,
        RoleId.PavlovsDog => PavlovsOwner.PavlovsDogCanUseVent,
        RoleId.OrientalShaman => OrientalShaman.OrientalShamanCanUseVent,
        RoleId.Vulture => Vulture.VultureCanUseVent,
        RoleId.WaveCannonJackal or RoleId.Bullet => WaveCannonJackal.WaveCannonJackalCanUseVent,
        RoleId.SidekickWaveCannon => Jackal.JackalCanUseVent,
        _ => false,
    };
    internal static RoleTypes NativeRole(RoleId role, bool vent) => SHRNeutralActionAbility.Supports(role) ? SHRNeutralActionAbility.ControlRoleFor(role, true)
        : role == RoleId.OrientalShaman ? RoleTypes.Impostor
        : role is RoleId.Hitman or RoleId.LoversBreaker or RoleId.PavlovsDog ? RoleTypes.Impostor : UsesImpostorControls(role) ? RoleTypes.Phantom
        : vent && role is RoleId.Workperson or RoleId.Tuna or RoleId.Teruteru or RoleId.Sidekick or RoleId.JackalFriends or RoleId.OrientalShaman or RoleId.Vulture or RoleId.SidekickWaveCannon or RoleId.Bullet ? RoleTypes.Engineer : RoleTypes.Crewmate;

    internal static void AttachIfSupported(ExPlayerControl player)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || !Supports(player.Role) || player.GetAbility<SHRNeutralRoleAbility>() != null) return;
        player.AttachAbility(new SHRNeutralRoleAbility(), new AbilityParentRole(player, player.roleBase));
    }

    public override void AttachToAlls()
    {
        SubscribeWithAbility(FixedUpdateEvent.Instance, UpdateOptions);
        SubscribeWithAbility(ReportDeadBodyHostEvent.Instance, data =>
        {
            if (data.reporter != Player.Player) return;
            if (data.target == null && Player.GetAbility<BulletAbility>()?.SHRBlocksEmergency == true)
                data.CanReport = false;
            if (data.target == null && Player.GetAbility<CanUseEmergencyButtonAbility>()?.CanCallMeeting == false
                || data.target != null && Player.GetAbility<CanUseReportButtonAbility>()?.CanReport == false)
                data.CanReport = false;
        });
    }

    private void UpdateOptions()
    {
        if (!Player.IsAlive() || Player.Data.Disconnected || !SHRPlayerOptions.IsVanillaGuest(Player.Player)
            || UnityEngine.Time.unscaledTime < nextOptions || !SHRGameLifecycle.IsReady
            || AmongUsClient.Instance?.GameState != InnerNet.InnerNetClient.GameStates.Started || AmongUsClient.Instance.IsGameOver || SHRAntiBlackout.Active) return;
        nextOptions = UnityEngine.Time.unscaledTime + 0.2f;
        float light = SHRMadKillerSupport.LightFraction();
        bool vision = Player.HasImpostorVision();
        var controls = SHRMeetingChat.GetCurrentViewRole(Player.Player, Player.Player);
        if (lastControls != controls)
        {
            lastControls = controls;
            if (Player.Role is RoleId.PavlovsDog or RoleId.PavlovsOwner) SHRRoleTypeUpdater.RequestUpdate(Player);
            else SHRRoleAssignment.RefreshChangedRole(Player);
        }
        if (lastLight == light && lastVision == vision) return;
        lastLight = light;
        lastVision = vision;
        SHRPlayerOptions.Send(Player.Player);
    }

    internal static bool RejectRepair(SystemTypes system, byte amount, System.Func<TaskTypes, bool> canUse)
    {
        TaskTypes? task = system switch
        {
            SystemTypes.Electrical when amount < 5 => TaskTypes.FixLights,
            SystemTypes.Comms when amount < 128 => TaskTypes.FixComms,
            SystemTypes.LifeSupp when amount < 128 => TaskTypes.RestoreOxy,
            SystemTypes.Reactor or SystemTypes.Laboratory or SystemTypes.HeliSabotage when amount < 128 => TaskTypes.ResetReactor,
            _ => null,
        };
        return task.HasValue && !canUse(task.Value);
    }

    private static bool AllowRepair(SystemTypes systemType, PlayerControl player, byte amount)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles) || player?.Data == null) return true;
        ExPlayerControl ex = player;
        return ex == null || !Supports(ex.Role) || ex.GetAbility<SabotageCanUseAbility>() is not { } repair
            || !RejectRepair(systemType, amount, repair.TryUse);
    }

    [HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.UpdateSystem), new[] { typeof(SystemTypes), typeof(PlayerControl), typeof(byte) })]
    public static class ByteRepairPatch
    {
        public static bool Prefix(SystemTypes systemType, PlayerControl player, byte amount) => AllowRepair(systemType, player, amount);
    }

    [HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.UpdateSystem), new[] { typeof(SystemTypes), typeof(PlayerControl), typeof(MessageReader) })]
    public static class ReaderRepairPatch
    {
        public static bool Prefix(SystemTypes systemType, PlayerControl player, [HarmonyArgument(2)] MessageReader reader)
        {
            if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles) || player?.Data == null) return true;
            var copy = MessageReader.Get(reader);
            try { return AllowRepair(systemType, player, copy.ReadByte()); }
            finally { copy.Recycle(); }
        }
    }
}
