using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using HarmonyLib;
using InnerNet;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;

namespace SuperNewRoles.Mode;

public static class SHRRoleTypeUpdater
{
    private sealed record Request(ExPlayerControl Player, RoleId Role);
    private static readonly Dictionary<byte, Request> pending = new();
    private static readonly Dictionary<byte, (uint NetId, RoleId Role, RoleTypes Controls)> applied = new();
    private static float nextUpdate;

    internal static void RecordAssigned(ExPlayerControl player, RoleTypes controls)
        => applied[player.PlayerId] = (player.Player.NetId, player.Role, controls);

    internal static void Clear()
    {
        pending.Clear();
        applied.Clear();
        nextUpdate = 0f;
    }

    internal static void RequestUpdate(ExPlayerControl player)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || player?.Data == null || !SHRPlayerOptions.IsVanillaGuest(player.Player)) return;
        pending[player.PlayerId] = new(player, player.Role);
    }

    internal static bool IsCurrent(RoleId requested, RoleId actual, bool alive, bool connected)
        => requested == actual && alive && connected;

    private static void Flush()
    {
        var client = AmongUsClient.Instance;
        if (client?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || client.GameState != InnerNetClient.GameStates.Started || client.IsGameOver) return;
        if (SHRRoleAssignment.Capturing || SHRRoleAssignment.Initializing || SHRAntiBlackout.Active || SHRBalancerMeeting.Active
            || MeetingHud.Instance != null || ExileController.Instance != null || !SHRGameLifecycle.IsReady) return;
        if (pending.Count == 0) { nextUpdate = 0f; return; }
        if (UnityEngine.Time.unscaledTime < nextUpdate) return;
        foreach (var pair in pending.ToArray())
        {
            var player = pair.Value.Player;
            if (player?.Data != null && !player.Data.Disconnected && player.IsAlive()
                && SHRRoleAssignment.HoldingHideAndSeekControls(player.Player)) continue;
            pending.Remove(pair.Key);
            if (player?.Data == null || ExPlayerControl.ById(pair.Key) != player
                || !IsCurrent(pair.Value.Role, player.Role, player.IsAlive(), !player.Data.Disconnected)
                || !SHRPlayerOptions.IsVanillaGuest(player.Player)) continue;
            RoleTypes role = SHRMeetingChat.GetCurrentViewRole(player.Player, player.Player);
            if (applied.TryGetValue(player.PlayerId, out var previous)
                && previous == (player.Player.NetId, player.Role, role)) continue;
            SHRSpawnPositionGuard.Capture(player, "control role change");
            SHRRoleAssignment.RefreshChangedRole(player, refreshOptions: false);
            SHRMeetingChat.SendState(player.Player, player.Player, hide: false, overrideRole: role);
            SHRPlayerOptions.Send(player.Player, controlRole: role,
                killCooldown: SHRKillRequests.RemainingCooldown(player.Player), resetKill: true,
                abilityCooldown: SHRPlayerOptions.AbilityCooldown(player), resetAbility: true);
            RecordAssigned(player, role);
            Logger.Debug($"RoleType applied player={player.PlayerId} custom={player.Role} controls={role}", "SHR.RoleType");
            nextUpdate = UnityEngine.Time.unscaledTime + 0.1f;
            break;
        }
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    public static class UpdatePatch { public static void Postfix() => Flush(); }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.CoStartGame))]
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnDisconnected))]
    public static class ClearPatch { public static void Prefix() => Clear(); }
}
