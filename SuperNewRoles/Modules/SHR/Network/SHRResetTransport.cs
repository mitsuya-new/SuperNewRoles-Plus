using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Hazel;
using InnerNet;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;

namespace SuperNewRoles.Mode;

internal static class SHRResetTransport
{
    internal readonly record struct CooldownReset(float? Kill, float? Ability, PlayerControl ProtectedTarget)
    {
        internal CooldownReset Merge(CooldownReset next)
            => new(next.Kill ?? Kill, next.Ability ?? Ability,
                next.Kill.HasValue ? next.ProtectedTarget : ProtectedTarget);
    }

    private sealed class Pending
    {
        internal PlayerControl Player;
        internal int Game;
        internal int Client;
        internal RoleId Role;
        internal byte[] LatestOptions;
        internal CooldownReset Cooldowns;
        internal bool ResetSent;
    }

    private static readonly Dictionary<byte, Pending> Resets = new();

    private static bool Valid(Pending pending)
    {
        var client = AmongUsClient.Instance;
        var player = pending.Player;
        return client?.AmHost == true && client.GameId == pending.Game && !client.IsGameOver
            && client.GameState == InnerNetClient.GameStates.Started && ModeManager.IsMode(ModeId.SuperHostRoles)
            && player?.Data != null && !player.Data.Disconnected && !player.Data.IsDead
            && client.GetClientIdFromCharacter(player) == pending.Client && ((ExPlayerControl)player).Role == pending.Role;
    }

    internal static bool QueueOptions(PlayerControl player, byte[] packet)
    {
        if (!Resets.TryGetValue(player.PlayerId, out var pending)) return false;
        if (pending.Player != player || !Valid(pending)) { Resets.Remove(player.PlayerId); return false; }
        pending.LatestOptions = packet;
        return true;
    }

    internal static CooldownReset IncludePendingReset(PlayerControl player, CooldownReset requested)
    {
        if (Resets.TryGetValue(player.PlayerId, out var pending)
            && pending.Player == player && !pending.ResetSent && Valid(pending))
            return pending.Cooldowns.Merge(requested);
        return requested;
    }

    internal static void Schedule(PlayerControl player, byte[] resets, byte[] restore, CooldownReset cooldowns)
    {
        var client = AmongUsClient.Instance;
        var pending = new Pending
        {
            Player = player, Game = client.GameId, Client = client.GetClientIdFromCharacter(player),
            Role = ((ExPlayerControl)player).Role,
            Cooldowns = cooldowns,
        };
        Resets[player.PlayerId] = pending;
        ScheduleStages(Current, () =>
        {
            pending.ResetSent = true;
            Send(resets, SendOption.None);
        }, () =>
        {
            try
            {
                Send(restore, SendOption.Reliable);
                if (pending.LatestOptions != null) Send(pending.LatestOptions, SendOption.Reliable);
            }
            finally { Resets.Remove(player.PlayerId); }
        }, (action, delay) => new LateTask(action, delay, "SHR cooldown transport stage"));

        bool Current()
        {
            if (!Resets.TryGetValue(player.PlayerId, out var current) || current != pending) return false;
            if (Valid(pending)) return true;
            Resets.Remove(player.PlayerId);
            return false;
        }
    }

    internal static void ScheduleStages(Func<bool> current, Action reset, Action restore, Action<Action, float> schedule)
    {
        schedule(() => { if (current()) reset(); }, 0.2f);
        schedule(() => { if (current()) restore(); }, 1.2f);
    }

    private static void Send(byte[] bytes, SendOption delivery)
    {
        var writer = MessageWriter.Get(delivery);
        try { writer.Write(bytes); AmongUsClient.Instance.SendOrDisconnect(writer); }
        finally { writer.Recycle(); }
    }

    internal static void Clear() => Resets.Clear();
    internal static void Cancel(PlayerControl player) => Resets.Remove(player.PlayerId);

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start))]
    internal static class MeetingPatch
    {
        public static void Prefix()
        {
            var pending = Resets.Values.ToArray();
            Resets.Clear();
            foreach (var request in pending)
                if (Valid(request)) SHRPlayerOptions.Send(request.Player);
        }
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnDisconnected))]
    internal static class DisconnectPatch { public static void Prefix() => Clear(); }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
    internal static class EndPatch { public static void Prefix() => Clear(); }
}
