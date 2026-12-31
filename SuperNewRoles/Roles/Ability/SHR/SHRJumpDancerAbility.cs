using System;
using System.Collections.Generic;
using System.Linq;
using InnerNet;
using SuperNewRoles.CustomOptions.Categories;
using SuperNewRoles.Events;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Ability;
using UnityEngine;

namespace SuperNewRoles.Mode;

public sealed class SHRJumpDancerAbility : AbilityBase
{
    private sealed record Jump(ExPlayerControl Player, Vector2 Origin, float Began, bool WasDead);
    private readonly Dictionary<byte, Jump> nativeJumps = new();
    private bool initialized;
    private float readyAt;
    private JumpDancerAbility core;
    private JumpDancerAbility Core => core ??= Player.GetAbility<JumpDancerAbility>();
    internal float Remaining => Math.Max(0f, readyAt - Time.unscaledTime);
    internal static float Duration => 0.9f;
    internal static float Height(float elapsed)
    {
        if (elapsed <= 0.1f || elapsed >= 0.9f) return 0f;
        if (elapsed <= 0.3f) return (elapsed - 0.1f) * 2f;
        if (elapsed <= 0.5f) return (0.5f - elapsed) * 2f;
        if (elapsed <= 0.7f) return elapsed - 0.5f;
        return 0.9f - elapsed;
    }

    internal static bool IsJumping(PlayerControl player) => player != null
        && ExPlayerControl.ExPlayerControls.Any(source => source.GetAbilities<JumpDancerAbility>()
            .Any(ability => ability.JumpingPlayerIds.ContainsKey(player.PlayerId))
            || source.GetAbility<SHRJumpDancerAbility>()?.nativeJumps.ContainsKey(player.PlayerId) == true);

    internal static bool CanAffect(bool affectsGhosts, bool dead, bool disconnected, bool alreadyJumping)
        => !disconnected && (!dead || affectsGhosts) && !alreadyJumping;

    internal static void AttachIfSupported(ExPlayerControl player)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || player?.Role != RoleId.JumpDancer || player.GetAbility<SHRJumpDancerAbility>() != null) return;
        player.AttachAbility(new SHRJumpDancerAbility(), new AbilityParentRole(player, player.roleBase));
    }

    public override void AttachToAlls()
    {
        if (SHRPlayerOptions.IsVanillaGuest(Player.Player))
            Player.AttachAbility(new SHRAbilityTriggerAbility(SHRAbilityTrigger.Pet, _ => Activate(), CanUse), new AbilityParentAbility(this));
        SubscribeWithAbility(FixedUpdateEvent.Instance, Tick);
        SubscribeWithAbility(PreCalledMeetingEvent.Instance, _ => Stop());
        SubscribeWithAbility(WrapUpEvent.Instance, _ => Reset(false));
    }

    private bool CanUse() => initialized && Remaining <= 0f && Player.IsAlive() && !IsJumping(Player.Player);

    private void Reset(bool initial)
    {
        if (Core == null) return;
        readyAt = Time.unscaledTime + (initial ? SHRKillRequests.InitialCooldown(Core.DefaultTimer, GameSettingOptions.InitialCooldown) : Core.DefaultTimer);
        SHRPlayerOptions.Send(Player.Player, abilityCooldown: Remaining, resetAbility: Player.IsAlive());
    }

    [CustomRPC]
    public static void RpcRequestJump(ExPlayerControl source)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)) return;
        source?.GetAbility<SHRJumpDancerAbility>()?.Activate();
    }

    internal bool Activate(bool fromVent = false)
    {
        if (!CanUse() || Core == null || !SHRAbilityTriggerPatches.CanActivate(Player.Player, allowVentInput: fromVent)) return false;
        float radius = ShipStatus.Instance.CalculateLightRadius(Player.Data);
        var players = ExPlayerControl.ExPlayerControls.Where(target => target.Data != null
            && CanAffect(Core.AffectsGhosts, target.IsDead(), target.Data.Disconnected, IsJumping(target.Player))
            && (target.PlayerId == Player.PlayerId || Vector2.Distance(target.GetTruePosition(), Player.GetTruePosition()) <= radius)
            && ((!target.Player.inVent && !target.Player.walkingToVent) || fromVent && target.PlayerId == Player.PlayerId)
            && !target.Player.onLadder && !target.Player.inMovingPlat
            && !SHRVentTrapEffects.IsStunned(target.Player) && !PenguinAbility.IsDragged(target.Player)
            && !SHRRocketFlight.IsFlying(target) && !SHRFlightSync.IsFlying(target.Player)
            && !SHRNunPlatform.IsPassenger(target.Player)
            && !(ShipStatus.Instance?.TryCast<FungleShipStatus>()?.Zipline?.playerIdHands.ContainsKey(target.PlayerId) == true)
            && (SHRPlayerOptions.IsVanillaGuest(target.Player) || Core.CanJumpSHR(target.Player))).ToArray();
        if (!players.Any(target => target.PlayerId == Player.PlayerId)) return false;
        var natives = players.Where(target => SHRPlayerOptions.IsVanillaGuest(target.Player)).ToArray();
        foreach (var target in natives)
            nativeJumps[target.PlayerId] = new Jump(target, target.transform.position, Time.unscaledTime, target.IsDead());
        JumpDancerAbility.RpcSetSHRJump(Core, players.Select(target => target.Player).ToArray(), natives.Select(target => target.PlayerId).ToArray());
        if (natives.Length > 0) SHRRoleNameDisplay.Refresh();
        foreach (var target in natives) SHRPlayerOptions.Send(target.Player);
        Reset(false);
        return true;
    }

    private void Tick()
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started || AmongUsClient.Instance.IsGameOver)
        {
            Stop();
            return;
        }
        if (!SHRGameLifecycle.IsReady || SHRAntiBlackout.Active || Core == null) return;
        if (!initialized) { initialized = true; Reset(true); }
        if (MeetingHud.Instance != null || ExileController.Instance != null) { Stop(); return; }
        foreach (var pair in nativeJumps.ToArray())
        {
            var jump = pair.Value;
            var target = jump.Player;
            float elapsed = Time.unscaledTime - jump.Began;
            if (target?.Data == null || target.Data.Disconnected || target.IsDead() != jump.WasDead || target.Player.onLadder || target.Player.inMovingPlat)
            {
                nativeJumps.Remove(pair.Key);
                JumpDancerAbility.RpcFinishSHRJump(Core, pair.Key);
                if (target?.Data != null && !target.Data.Disconnected) SHRPlayerOptions.Send(target.Player);
                continue;
            }
            SHRVanillaRpcRouter.Teleport(target, jump.Origin + new Vector2(0f, Height(elapsed)), force: elapsed >= Duration, allowDead: jump.WasDead);
            target.MyPhysics.body.velocity = Vector2.zero;
            if (elapsed < Duration) continue;
            nativeJumps.Remove(pair.Key);
            JumpDancerAbility.RpcFinishSHRJump(Core, pair.Key);
            SHRPlayerOptions.Send(target.Player);
        }
    }

    private void Stop()
    {
        var jumps = nativeJumps.Values.ToArray();
        nativeJumps.Clear();
        if (Core != null && Core.JumpingPlayerIds.Count > 0 && AmongUsClient.Instance?.AmHost == true)
            JumpDancerAbility.RpcClearSHRJump(Core);
        foreach (var jump in jumps)
            if (jump.Player?.Data != null && !jump.Player.Data.Disconnected)
            {
                if (AmongUsClient.Instance?.AmHost == true && MeetingHud.Instance == null && ExileController.Instance == null)
                    SHRVanillaRpcRouter.Teleport(jump.Player, jump.Origin, force: true, allowDead: jump.WasDead);
                SHRPlayerOptions.Send(jump.Player.Player);
            }
    }

    public override void DetachToAlls() => Stop();
}
