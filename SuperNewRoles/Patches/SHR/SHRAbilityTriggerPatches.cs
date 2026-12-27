using System;
using System.Linq;
using System.Collections.Generic;
using AmongUs.GameOptions;
using HarmonyLib;
using InnerNet;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Ability;
using UnityEngine;

namespace SuperNewRoles.Mode;

public static class SHRAbilityTriggerPatches
{
    private static readonly Dictionary<byte, object> phantomRecoveries = new();
    private const float SeekerPetWindow = 0.45f;
    private sealed record SeekerPetAttempt(int GameId, PlayerControl Player, RoleId Role, PlayerControl Target, float ExpiresAt);
    private static readonly Dictionary<byte, SeekerPetAttempt> SeekerPetAttempts = new();
    private static bool IsHostMode => AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost
        && ModeManager.IsMode(ModeId.SuperHostRoles);

    private static SHRAbilityTriggerAbility Find(PlayerControl player, SHRAbilityTrigger source)
    {
        ExPlayerControl exPlayer = player;
        return exPlayer?.GetAbilities<SHRAbilityTriggerAbility>().FirstOrDefault(a => a.Triggers.HasFlag(source));
    }

    internal static bool CanActivate(PlayerControl player, bool allowVentInput = false)
        => IsHostMode && CanUseAbilityInput(player, allowVentInput);

    private static bool CanUseAbilityInput(PlayerControl player, bool allowVentInput = false)
        => ModeManager.IsMode(ModeId.SuperHostRoles) && SHRGameLifecycle.IsReady
            && !SHRAntiBlackout.Active && !SHRBalancerMeeting.Active && MeetingHud.Instance == null && ExileController.Instance == null
            && player != null && player.Data != null && !player.Data.IsDead && !player.Data.Disconnected
            && !SHRVentTrapEffects.IsStunned(player) && !SHRJumpDancerAbility.IsJumping(player)
            && ((ExPlayerControl)player).GetAbility<SHRVentTrapperAbility>()?.Planting != true
            && !PenguinAbility.IsDragged(player) && !SHRRocketFlight.IsFlying(player) && !SHRNunPlatform.IsPassenger(player) && !SHRFlightSync.IsFlying(player)
            && (allowVentInput || !player.inVent && !player.walkingToVent) && !player.onLadder && !player.inMovingPlat
            && !(ShipStatus.Instance?.TryCast<FungleShipStatus>()?.Zipline?.playerIdHands.ContainsKey(player.PlayerId) == true);

    private static bool Activate(PlayerControl player, SHRAbilityTriggerAbility ability, SHRAbilityTrigger source,
        PlayerControl target = null)
    {
        if (!CanActivate(player)) return false;
        try
        {
            bool accepted = ability.TryActivate(source, Time.unscaledTime, target);
            Logger.Debug($"Trigger player={player.PlayerId} source={source} accepted={accepted} remaining={ability.RemainingCooldown(Time.unscaledTime)}", "SHR.Controls");
            return accepted;
        }
        catch (Exception ex) { Logger.Error($"SHR {source} trigger failed for {player.PlayerId}: {ex}"); return false; }
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.TryPet))]
    public static class LocalPetPatch
    {
        public static void Postfix(PlayerControl __instance)
        {
            if (!__instance.AmOwner || !__instance.petting || !CanUseAbilityInput(__instance)) return;

            ExPlayerControl player = __instance;
            if (player?.Role == RoleId.EvilScientist
                && player.GetAbility<InvisibleAbility>() is { } invisible && invisible.actionButton != null)
            {
                __instance.MyPhysics.RpcCancelPet();
                __instance.MyPhysics.CancelPet();
                invisible.OnClickEvent();
                return;
            }

            if (IsHostMode) HandlePet(__instance);
        }
    }

    [HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.HandleRpc))]
    public static class RemotePetPatch
    {
        public static void Postfix(PlayerPhysics __instance, [HarmonyArgument(0)] byte callId)
        {
            if (IsHostMode && callId == (byte)RpcCalls.Pet && __instance.myPlayer != null)
                HandlePet(__instance.myPlayer);
        }
    }

    private static void HandlePet(PlayerControl player)
    {
        if (TryHandleSeekerPet(player)) return;
        ActivatePetAbility(player, cancelPet: true);
    }

    private static bool TryHandleSeekerPet(PlayerControl player)
    {
        if (!SHRRoleAssignment.IsHideAndSeekHider(player) || !CanActivate(player)) return false;
        ExPlayerControl ex = player;
        var client = AmongUsClient.Instance;
        float now = Time.unscaledTime;
        if (SeekerPetAttempts.TryGetValue(player.PlayerId, out var first) && first.GameId == client.GameId
            && first.Player == player && first.Role == ex.Role)
        {
            if (now > first.ExpiresAt) CompleteSinglePet(first);
            else
            {
                SeekerPetAttempts.Remove(player.PlayerId);
                CancelPet(player);
                if (SHRKillRequests.FindHideAndSeekPetTarget(player) == first.Target
                    && SHRKillRequests.RemainingCooldown(player) <= 0f)
                    SHRKillRequests.Prefix(player, first.Target);
                return true;
            }
        }

        var target = SHRKillRequests.FindHideAndSeekPetTarget(player);
        if (target == null) return false;

        CancelPet(player);
        var attempt = new SeekerPetAttempt(client.GameId, player, ex.Role, target, now + SeekerPetWindow);
        SeekerPetAttempts[player.PlayerId] = attempt;
        new LateTask(() => CompleteSinglePet(attempt), SeekerPetWindow, "SHR Hide and Seek pet input");
        return true;
    }

    private static void CompleteSinglePet(SeekerPetAttempt attempt)
    {
        if (attempt.Player == null || !SeekerPetAttempts.TryGetValue(attempt.Player.PlayerId, out var current)
            || !ReferenceEquals(current, attempt)) return;
        SeekerPetAttempts.Remove(attempt.Player.PlayerId);
        if (AmongUsClient.Instance?.GameId != attempt.GameId || !CanActivate(attempt.Player)
            || ((ExPlayerControl)attempt.Player)?.Role != attempt.Role) return;
        ActivatePetAbility(attempt.Player, cancelPet: false);
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.CoStartGame))]
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnDisconnected))]
    private static class ClearSeekerPetAttemptsPatch
    {
        private static void Prefix() => SeekerPetAttempts.Clear();
    }

    private static void ActivatePetAbility(PlayerControl player, bool cancelPet)
    {
        var ability = Find(player, SHRAbilityTrigger.Pet);
        Logger.Debug($"Pet received player={player.PlayerId} handler={ability != null} allowed={CanActivate(player)}", "SHR.Controls");
        if (ability == null || !CanActivate(player)) return;
        if (!ability.TryConsumeInput(Time.unscaledTime)) return;
        if (cancelPet) CancelPet(player);
        Activate(player, ability, SHRAbilityTrigger.Pet);
    }

    private static void CancelPet(PlayerControl player)
    {
        player.MyPhysics.RpcCancelPet();
        player.MyPhysics.CancelPet();
    }

    internal static SHRAbilityTrigger GetShapeshiftTrigger(bool isSelf)
        => isSelf ? SHRAbilityTrigger.ShapeshiftSelf : SHRAbilityTrigger.Shapeshift;

    public static bool HandleShapeshift(PlayerControl player, PlayerControl target)
    {
        if (!IsHostMode) return false;
        if (((ExPlayerControl)player).Role == RoleId.RemoteSheriff)
        {
            player.RpcRejectShapeshift();
            ((ExPlayerControl)player).GetAbility<Roles.Crewmate.RemoteSheriffAbility>()?.TryShoot(target);
            return true;
        }
        if (((ExPlayerControl)player).Role is RoleId.Cupid or RoleId.Truelover)
        {
            player.RpcRejectShapeshift();
            return true;
        }
        if (SHRCamouflagerController.BlocksShape(player, target))
        {
            player.RpcRejectShapeshift();
            return true;
        }
        if (((ExPlayerControl)player).Role == Roles.RoleId.SerialKiller)
        {
            player.RpcRejectShapeshift();
            return true;
        }
        if (((ExPlayerControl)player).GetAbility<SHRBatchRoleAbility>() is { } batch && batch.HandleShape(target)) return true;
        if (((ExPlayerControl)player).GetAbility<SHRMadRaccoonAbility>() is { } raccoon) return raccoon.HandleShape(target);
        var source = GetShapeshiftTrigger(player.PlayerId == target.PlayerId);
        var ability = Find(player, source);
        if (ability == null) return false;
        player.RpcRejectShapeshift();
        if (!CanActivate(player) || target.Data == null || target.Data.Disconnected
            || (target.Data.IsDead && source == SHRAbilityTrigger.Shapeshift)
            || !ability.TryConsumeInput(Time.unscaledTime)) return true;
        Activate(player, ability, source, target);
        if (CanActivate(player))
            SHRPlayerOptions.Send(player, abilityCooldown: ((ExPlayerControl)player).Role is Roles.RoleId.EvilSpeedBooster
                ? SHRPlayerOptions.AbilityCooldown(player) : ability.RemainingCooldown(Time.unscaledTime), resetAbility: true);
        return true;
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.CheckVanish))]
    public static class PhantomPatch
    {
        public static bool Prefix(PlayerControl __instance) => HandlePhantom(__instance);
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.HandleRpc))]
    public static class RemotePhantomPatch
    {
        public static bool Prefix(PlayerControl __instance, [HarmonyArgument(0)] byte callId)
            => (callId != (byte)RpcCalls.CheckVanish && callId != (byte)RpcCalls.StartVanish)
                || HandlePhantom(__instance);
    }

    private static bool HandlePhantom(PlayerControl player)
    {
        if (!IsHostMode) return true;
        var ability = Find(player, SHRAbilityTrigger.Phantom);
        Logger.Debug($"Phantom received player={player.PlayerId} handler={ability != null} allowed={CanActivate(player)}", "SHR.Controls");
        if (ability == null) return true;
        if (player?.Data == null || player.Data.IsDead || player.Data.Disconnected
            || AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started || AmongUsClient.Instance.IsGameOver) return false;
        RunPhantomInput(() => CanActivate(player) && ability.TryConsumeInput(Time.unscaledTime)
                && Activate(player, ability, SHRAbilityTrigger.Phantom), accepted =>
        {
            if (!CanRecoverActionInput(player)) return;
            ResetPhantomButton(player, PhantomRemaining(player, ability), rejected: !accepted);
        }, () => AcknowledgePhantom(player));
        return false;
    }

    private static void AcknowledgePhantom(PlayerControl player)
    {
        if (player.AmOwner) return;
        var client = AmongUsClient.Instance;
        int recipient = client.GetClientIdFromCharacter(player);
        if (recipient < 0) return;
        var token = new object();
        phantomRecoveries[player.PlayerId] = token;
        int game = client.GameId;
        var writer = client.StartRpcImmediately(player.NetId, (byte)RpcCalls.StartVanish, Hazel.SendOption.Reliable, recipient);
        client.FinishRpcImmediately(writer);
        new LateTask(() =>
        {
            if (!phantomRecoveries.TryGetValue(player.PlayerId, out var current) || current != token) return;
            phantomRecoveries.Remove(player.PlayerId);
            if (!IsHostMode || AmongUsClient.Instance.GameId != game || player?.Data == null
                || player.Data.Disconnected || player.Data.IsDead || !PlayerControl.AllPlayerControls.Contains(player)
                || AmongUsClient.Instance.GetClientIdFromCharacter(player) != recipient) return;
            var appear = AmongUsClient.Instance.StartRpcImmediately(player.NetId, (byte)RpcCalls.StartAppear, Hazel.SendOption.Reliable, recipient);
            appear.Write(false);
            AmongUsClient.Instance.FinishRpcImmediately(appear);
        }, 3f, "SHR finish acknowledged phantom animation");
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.CoStartGame))]
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnDisconnected))]
    public static class ClearPhantomRecoveryPatch
    {
        public static void Prefix() => phantomRecoveries.Clear();
    }

    private static float PhantomRemaining(ExPlayerControl exPlayer, SHRAbilityTriggerAbility ability)
        => exPlayer.GetAbility<WaveCannonAbility>()?.SHRController?.InputCooldown
                ?? (exPlayer.GetAbility<PenguinAbility>() is { IsHolding: true } penguin
                ? penguin.SHRAbilityCooldown : exPlayer.GetAbility<CamouflagerAbility>()?.SHRController?.RemainingCooldown
                    ?? exPlayer.GetAbility<SHRBatchRoleAbility>()?.RemainingCooldown
                    ?? exPlayer.GetAbility<SHRCrewActionAbility>()?.Remaining
                    ?? exPlayer.GetAbility<SHRBansheeAbility>()?.Remaining
                    ?? exPlayer.GetAbility<SHRConjurerAbility>()?.Remaining
                    ?? exPlayer.GetAbility<SHRShamanAbility>()?.Remaining
                    ?? exPlayer.GetAbility<SHRNeutralActionAbility>()?.Remaining
                    ?? exPlayer.GetAbility<SHRBlackHatHackerAbility>()?.Remaining
                    ?? exPlayer.GetAbility<SHRCrewBoostAbility>()?.Remaining
                    ?? exPlayer.GetAbility<SHRRocketAbility>()?.Remaining
                    ?? exPlayer.GetAbility<SHRPusherAbility>()?.Remaining ?? ability.RemainingCooldown(Time.unscaledTime));

    internal static void RunPhantomInput(Func<bool> activate, Action<bool> reset, Action acknowledge = null)
    {
        acknowledge?.Invoke();
        bool accepted = false;
        try
        {
            accepted = activate();
        }
        finally { reset(accepted); }
    }

    internal static float PhantomResetCooldown(float remaining, bool rejected)
        => rejected ? Math.Max(0.35f, remaining) : remaining;

    private static bool CanRecoverActionInput(PlayerControl player)
        => IsHostMode && !SHRAntiBlackout.Active && !SHRBalancerMeeting.Active
            && player?.Data != null && !player.Data.IsDead && !player.Data.Disconnected
            && AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started && !AmongUsClient.Instance.IsGameOver
            && MeetingHud.Instance == null && ExileController.Instance == null && SHRGameLifecycle.IsReady;

    private static void ResetPhantomButton(PlayerControl player, float remaining, bool rejected = false)
    {
        remaining = PhantomResetCooldown(remaining, rejected);
        if (player.AmOwner)
        {
            HudManager.Instance.AbilityButton.SetCoolDown(remaining, Mathf.Max(0.001f, remaining));
            return;
        }
        int clientId = AmongUsClient.Instance.GetClientIdFromCharacter(player);
        if (clientId < 0) return;
        RoleTypes controlRole = ControlRole(player);
        SHRPlayerOptions.Send(player, abilityCooldown: remaining,
            killCooldown: SHRKillRequests.RemainingCooldown(player), resetAbility: controlRole == RoleTypes.Phantom, resetKill: true,
            controlRole: controlRole);
    }

    private static RoleTypes ControlRole(ExPlayerControl exPlayer)
    {
        bool completed = exPlayer.GetAbility<SHRTestRoleAbility>()?.PhantomAbilityCompleted == true
            || exPlayer.GetAbility<SHRBatchRoleAbility>()?.Exhausted == true;
        return exPlayer.GetAbility<SHRNeutralActionAbility>()?.ControlRole
            ?? exPlayer.GetAbility<SHRShamanAbility>()?.ControlRole
            ?? (completed ? RoleTypes.Impostor : RoleTypes.Phantom);
    }
}
