using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InnerNet;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.Impostor;
using UnityEngine;

namespace SuperNewRoles.Mode;

internal static class SHRRocketFlight
{
    private sealed record Flight(ExPlayerControl Source, ExPlayerControl Target, Vector2 Start, float Top, float Began, bool Moveable)
    {
        internal SHRPositionSyncWindow Sync { get; } = new();
    }
    private static readonly Dictionary<byte, Flight> Flights = new();
    private static int gameId;
    internal static float Height(float start, float top, float elapsed) => Math.Min(top, start + Math.Max(0f, elapsed) * 6f);
    internal static float Top(float start, float mapTop) => Math.Max(start + 6f, mapTop + 8f);
    internal static bool IsFlying(ExPlayerControl player) => player != null && Flights.TryGetValue(player.PlayerId, out var flight)
        && flight.Target == player;

    internal static void Begin(ExPlayerControl source, ExPlayerControl target)
    {
        if (Flights.ContainsKey(target.PlayerId)) return;
        gameId = AmongUsClient.Instance.GameId;
        Vector2 start = target.transform.position;
        float mapTop = ShipStatus.Instance?.AllVents?.Where(vent => vent != null)
            .Select(vent => vent.transform.position.y).DefaultIfEmpty(start.y).Max() ?? start.y;
        bool moveable = source.GetAbility<RocketAbility>()?.GrabAbility?.MovementBeforeGrab(target) ?? target.Player.moveable;
        Flights[target.PlayerId] = new Flight(source, target, start, Top(start.y, mapTop), Time.unscaledTime, moveable);
        if (target.AmOwner) target.Player.moveable = false;
        SHRPlayerOptions.Send(target.Player);
    }

    private static void Clear()
    {
        var targets = Flights.Values.ToArray();
        Flights.Clear();
        foreach (var flight in targets)
            if (flight.Target?.Data != null && flight.Target.AmOwner && flight.Target.IsAlive())
                flight.Target.Player.moveable = flight.Moveable;
    }

    internal static void FinishForMeeting()
    {
        var client = AmongUsClient.Instance;
        if (client?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles) || client.GameId != gameId) return;
        var flights = Flights.Values.ToArray();
        Flights.Clear();
        foreach (var flight in flights)
        {
            if (flight.Target?.Data == null || flight.Target.Data.Disconnected) continue;
            if (flight.Target.IsAlive()) flight.Target.CustomDeath(CustomDeathType.LaunchByRocket, source: flight.Source);
            ReturnAfterDeath(flight);
        }
    }

    private static void ReturnAfterDeath(Flight flight)
    {
        var target = flight.Target;
        if (target?.Data == null || target.Data.Disconnected || !target.IsDead()) return;
        SHRVanillaRpcRouter.Teleport(target, flight.Start, force: true, allowDead: true);
        target.MyPhysics.body.velocity = Vector2.zero;
        if (target.AmOwner) target.Player.moveable = flight.Moveable;
        SHRPlayerOptions.Send(target.Player);
    }

    private static void Update()
    {
        var client = AmongUsClient.Instance;
        if (client?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || client.GameState != InnerNetClient.GameStates.Started || client.IsGameOver)
        {
            Clear();
            return;
        }
        if (Flights.Count > 0 && gameId != client.GameId) Clear();
        if (!SHRAntiBlackout.Active)
            foreach (var player in ExPlayerControl.ExPlayerControls.ToArray())
            {
                player.GetAbility<PenguinAbility>()?.SyncHeldPosition();
                player.GetAbility<RocketAbility>()?.GrabAbility?.SyncHeldPosition();
            }
        foreach (var pair in Flights.ToArray())
        {
            var flight = pair.Value;
            var target = flight.Target;
            if (target?.Data == null || target.Data.Disconnected || target.IsDead())
            {
                Flights.Remove(pair.Key);
                ReturnAfterDeath(flight);
                continue;
            }
            if (SHRAntiBlackout.Active) continue;
            bool meeting = MeetingHud.Instance != null || ExileController.Instance != null;
            float y = Height(flight.Start.y, flight.Top, Time.unscaledTime - flight.Began);
            if (!meeting)
            {
                SHRCarriedPositionSync.Fly(target, new Vector2(flight.Start.x, y), flight.Sync);
            }
            if (!meeting && y < flight.Top) continue;
            Flights.Remove(pair.Key);
            target.CustomDeath(CustomDeathType.LaunchByRocket, source: flight.Source);
            if (!meeting) RocketLaunchAbility.RpcSHRFirework(target);
            ReturnAfterDeath(flight);
        }
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    public static class UpdatePatch { public static void Postfix() => Update(); }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.StartMeeting))]
    public static class MeetingPatch { public static void Prefix() => FinishForMeeting(); }
}
