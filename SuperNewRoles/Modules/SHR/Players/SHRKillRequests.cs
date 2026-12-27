using System.Collections.Generic;
using HarmonyLib;
using SuperNewRoles.CustomOptions.Categories;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.Ability.CustomButton;
using UnityEngine;

namespace SuperNewRoles.Mode;

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.CheckMurder))]
public static class SHRKillRequests
{
    private static readonly Dictionary<byte, float> ReadyAt = new();
    private static readonly HashSet<byte> ReplayingSingle = new();
    public static void Reset() { ReadyAt.Clear(); ReplayingSingle.Clear(); }

    internal static void ReplaySingle(PlayerControl player, PlayerControl target)
    {
        if (player == null || target == null || !ReplayingSingle.Add(player.PlayerId)) return;
        try { Prefix(player, target); }
        finally { ReplayingSingle.Remove(player.PlayerId); }
    }

    internal static void SetRemainingCooldown(PlayerControl player, float remaining, PlayerControl protectedTarget = null)
    {
        ReadyAt[player.PlayerId] = Time.unscaledTime + Mathf.Max(0f, remaining);
        SHRPlayerOptions.Send(player, killCooldown: remaining, resetKill: true, protectedTarget: protectedTarget);
    }

    public static float RemainingCooldown(PlayerControl player)
        => player.AmOwner ? Mathf.Max(0f, player.killTimer) : ReadyAt.TryGetValue(player.PlayerId, out float ready)
            ? Mathf.Max(0f, ready - Time.unscaledTime)
            : InitialCooldown(SHRPlayerOptions.KillCooldown(player), GameSettingOptions.InitialCooldown);

    internal static float InitialCooldown(float cooldown, InitialCooldownType setting) => setting switch
    {
        InitialCooldownType.Immediate => cooldown,
        InitialCooldownType.OneThird => cooldown / 3f,
        _ => 10f,
    };

    internal static float SpawnCooldown(float configured, InitialCooldownType setting, bool initialSpawn)
        => initialSpawn ? InitialCooldown(configured, setting) : configured;

    internal static bool NeedsInitialReset(bool impostorControls, float initial)
        => impostorControls && System.Math.Abs(initial - 10f) > 0.001f;

    public static void Initialize(bool initialSpawn = true)
    {
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost
            || !ModeManager.IsMode(ModeId.SuperHostRoles)) return;
        ReadyAt.Clear();
        foreach (var player in PlayerControl.AllPlayerControls)
        {
            if (!SHRPlayerOptions.IsVanillaGuest(player)) continue;
            float configured = SHRPlayerOptions.KillCooldown(player);
            float initial = SpawnCooldown(configured, GameSettingOptions.InitialCooldown, initialSpawn);
            ReadyAt[player.PlayerId] = Time.unscaledTime + initial;
            var role = SHRMeetingChat.GetCurrentViewRole(player, player);
            bool hasKillControls = RoleManager.Instance.GetRole(role)?.IsImpostor == true;
            bool reset = initialSpawn ? NeedsInitialReset(hasKillControls, initial) : hasKillControls;
            SHRPlayerOptions.Send(player, killCooldown: reset ? initial : null, resetKill: reset);
        }
    }

    internal static PlayerControl FindHideAndSeekPetTarget(PlayerControl player)
    {
        if (!SHRRoleAssignment.IsHideAndSeekHider(player) || SHRRoleAssignment.HoldingHideAndSeekControls(player)
            || !SHRPlayerOptions.IsVanillaGuest(player) || !SHRAbilityTriggerPatches.CanActivate(player))
            return null;

        ExPlayerControl killer = player;
        var ability = killer.GetAbility<CustomKillButtonAbility>();
        if (ability == null || ability.OnlyCrewmates || !ability.CanKill()
            || !SHRNeutralRoleAbility.UsesImpostorControls(killer.Role)
            || SHRNeutralActionAbility.UsesKillInput(killer.Role)
            || killer.GetAbility<SHRBlackHatHackerAbility>() != null
            || killer.GetAbility<WaveCannonAbility>()?.SHRController?.Busy == true)
            return null;

        return TargetCustomButtonBase.SetTarget(targetingPlayer: player, isTargetable: target =>
            target?.Player != null && SHRRoleAssignment.IsHideAndSeekSeeker(target.Player) &&
            !target.Player.onLadder && !target.Player.inMovingPlat &&
            ability.IsTargetable?.Invoke(target) != false &&
            !SHRWaveCannonController.IsProtected(target));
    }

    public static bool Prefix(PlayerControl __instance, PlayerControl target)
    {
        var client = AmongUsClient.Instance;
        if (client == null || !client.AmHost || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || !SHRPlayerOptions.IsVanillaGuest(__instance)) return true;
        ExPlayerControl killer = __instance;
        ExPlayerControl victim = target;
        if (killer.Role == Roles.RoleId.RemoteSheriff)
        {
            __instance.RpcMurderPlayer(target ?? __instance, false);
            return false;
        }
        if (killer.Role == SuperNewRoles.Roles.RoleId.OrientalShaman)
        {
            if (killer.GetAbility<SHRShamanAbility>()?.TryCreateFromKill(victim) != true)
                __instance.RpcMurderPlayer(target ?? __instance, false);
            return false;
        }
        if (killer.GetAbility<SHRNeutralActionAbility>() is { } neutral && SHRNeutralActionAbility.UsesKillInput(killer.Role))
        {
            if (!neutral.TryUseKill(victim)) __instance.RpcMurderPlayer(target ?? __instance, false);
            return false;
        }
        if (killer.GetAbility<SHRBlackHatHackerAbility>() is { } hacker)
        {
            if (!hacker.TryHackFromKill(victim)) __instance.RpcMurderPlayer(target ?? __instance, false);
            return false;
        }
        if (SHRCrewActionAbility.UsesGiftKill(killer.Role))
        {
            if (killer.GetAbility<SHRCrewActionAbility>()?.TryGiveFromKill(victim) != true)
                __instance.RpcMurderPlayer(target ?? __instance, false);
            return false;
        }
        if (!ReplayingSingle.Contains(__instance.PlayerId) && killer.GetAbility<SHRBansheeAbility>() is { } banshee)
        {
            banshee.HandleKill(target);
            return false;
        }
        if (killer.GetAbility<SHRRocketAbility>() is { } rocket)
        {
            rocket.TryGrabFromKill(target);
            return false;
        }
        var ability = killer.GetAbility<CustomKillButtonAbility>();
        var chief = killer.GetAbility<SuperNewRoles.Roles.Crewmate.ChiefAbility>();
        bool permitted = ability != null ? ability.CanKill() : __instance.Data.Role?.IsImpostor == true;
        if (SHRNeutralRoleAbility.Supports(killer.Role) && ability == null) permitted = false;
        if (chief != null) permitted = chief.CanAppointSHR;
        if (killer.Role is SuperNewRoles.Roles.RoleId.ToiletFan or SuperNewRoles.Roles.RoleId.NiceButtoner or SuperNewRoles.Roles.RoleId.Doorr or SuperNewRoles.Roles.RoleId.Conjurer or SuperNewRoles.Roles.RoleId.Rocket) permitted = false;
        if (killer.Role == SuperNewRoles.Roles.RoleId.DoubleKiller) permitted = true;
        if (killer.GetAbility<WaveCannonAbility>()?.SHRController?.Busy == true) permitted = false;
        if (SuperNewRoles.Roles.Crewmate.SquidSharedState.IsNoKillActive(killer)) permitted = false;
        if (killer.GetAbility<SHREvilHackerAbility>()?.FreezesMovement == true) permitted = false;
        if (killer.GetAbility<PenguinAbility>() is { } penguin && !penguin.CanUseNormalKill) permitted = false;
        if (killer.Role == SuperNewRoles.Roles.RoleId.Tasker
            && (!SuperNewRoles.Roles.Impostor.Tasker.TaskerCanKill
                || killer.GetAbility<SHRTestRoleAbility>()?.TaskerImpostor != true)) permitted = false;
        string rejection = null;
        if (!SHRAbilityTriggerPatches.CanActivate(__instance)) rejection = "actor unavailable";
        else if (target == null || target == __instance || target.Data == null || target.Data.IsDead
            || target.Data.Disconnected || target.inVent || target.onLadder || target.inMovingPlat) rejection = "target unavailable";
        else if (!permitted || SuperNewRoles.Patches.SetTargetPatch.IsMadKillerTeammate(killer, victim)
            || (ability?.IsTargetable?.Invoke(victim) == false)
            || (chief == null && (ability == null || ability.OnlyCrewmates) && target.Data.Role.IsImpostor)) rejection = "role permission";
        else if (SHRWaveCannonController.IsProtected(victim)) rejection = "wave cannon protection";
        else if (ReadyAt.TryGetValue(__instance.PlayerId, out float ready) && Time.unscaledTime < ready) rejection = "cooldown";
        else
        {
            Vector2 delta = target.GetTruePosition() - __instance.GetTruePosition();
            float distance = delta.magnitude;
            if (distance > GameManager.Instance.LogicOptions.GetKillDistance() + 0.5f
                || PhysicsHelpers.AnyNonTriggersBetween(__instance.GetTruePosition(), delta.normalized,
                    distance, Constants.ShipAndObjectsMask)) rejection = "range or wall";
        }
        if (rejection != null)
        {
            Logger.Debug($"Kill rejected player={__instance.PlayerId} target={target?.PlayerId} reason={rejection}", "SHR.Controls");
            if (rejection == "actor unavailable")
                Logger.Debug($"Kill actor state player={__instance.PlayerId} game={client.GameState} gameOver={client.IsGameOver}"
                    + $" transition={SHRAntiBlackout.Active} meeting={MeetingHud.Instance != null} exile={ExileController.Instance != null}"
                    + $" hud={HudManager.Instance != null} intro={HudManager.Instance?.IsIntroDisplayed}"
                    + $" dead={__instance.Data?.IsDead} disconnected={__instance.Data?.Disconnected}"
                    + $" vent={__instance.inVent} walkingToVent={__instance.walkingToVent} ladder={__instance.onLadder}"
                    + $" platform={__instance.inMovingPlat} dragged={PenguinAbility.IsDragged(killer)}"
                    + $" zipline={ShipStatus.Instance?.TryCast<FungleShipStatus>()?.Zipline?.playerIdHands.ContainsKey(__instance.PlayerId) == true}",
                    "SHR.Controls");
            __instance.RpcMurderPlayer(target ?? __instance, false);
            return false;
        }
        if (!ReplayingSingle.Contains(__instance.PlayerId) && killer.GetAbility<SHREvilHackerAbility>()?.HandleKill(target) == true) return false;
        ReadyAt[__instance.PlayerId] = Time.unscaledTime + Mathf.Max(0.35f, SHRPlayerOptions.KillCooldown(killer));
        if (chief != null)
        {
            chief.TryAppointSHR(victim);
            return false;
        }
        bool doubleMain = killer.Role == SuperNewRoles.Roles.RoleId.DoubleKiller;
        bool acted = !doubleMain && (ability?.TryKillTarget(victim) ?? false);
        if (ability == null || doubleMain) SHRMurderSync.Murder(killer, victim);
        Logger.Debug($"Kill request player={__instance.PlayerId} target={target.PlayerId} custom={ability != null} acted={acted}", "SHR.Controls");
        return false;
    }
}
