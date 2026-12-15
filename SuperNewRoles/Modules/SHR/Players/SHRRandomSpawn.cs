using System.Collections.Generic;
using HarmonyLib;
using SuperNewRoles.CustomOptions.Categories;
using SuperNewRoles.MapCustoms;
using SuperNewRoles.Modules;
using UnityEngine;

namespace SuperNewRoles.Mode;

internal static class SHRRandomSpawn
{
    private sealed record Spawn(PlayerControl Player, Vector2 Destination, float ReadyAt, float ExpiresAt);
    private static readonly Dictionary<byte, Spawn> Pending = new();
    private static readonly HashSet<byte> AwaitingChoice = new();
    private static readonly List<byte> Completed = new();
    private static bool initialQueued;

    internal static bool IsAirshipEnabled => ModeManager.IsMode(ModeId.SuperHostRoles)
        && MapEditSettingsOptions.AirshipSetting && MapEditSettingsOptions.AirshipRandomSpawn
        && GameOptionsManager.Instance?.CurrentGameOptions?.MapId == 4;

    private static bool Active => ModeManager.IsMode(ModeId.SuperHostRoles)
        && AmongUsClient.Instance?.AmHost == true
        && AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started
        && !AmongUsClient.Instance.IsGameOver;

    private static bool IsAlive(PlayerControl player) => player != null && player.Data != null
        && !player.notRealPlayer && !player.Data.Disconnected && !player.Data.IsDead;

    internal static void Clear()
    {
        Pending.Clear();
        AwaitingChoice.Clear();
        initialQueued = false;
    }

    private static void Queue(PlayerControl player, Vector2 position)
    {
        float now = Time.unscaledTime;
        Pending[player.PlayerId] = new(player, position, now + 0.25f, now + 12f);
    }

    private static void QueueRegularMap()
    {
        if (!Active) return;
        var locations = RandomSpawn.GetSHRLocations();
        if (locations == null) return;

        foreach (var player in PlayerControl.AllPlayerControls)
        {
            if (IsAlive(player))
                Queue(player, locations[Random.Range(0, locations.Length)]);
        }
    }

    [HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.SpawnPlayer))]
    private static class InitialSpawnPatch
    {
        public static void Postfix([HarmonyArgument(1)] bool initialSpawn)
        {
            if (!Active || !initialSpawn || initialQueued) return;
            initialQueued = true;
            QueueRegularMap();
        }
    }

    [HarmonyPatch(typeof(ExileController), nameof(ExileController.WrapUp))]
    private static class WrapUpPatch
    {
        public static void Postfix(ExileController __instance)
        {
            if (!Roles.Crewmate.BalancerAbility.IsAdditionalExileController(__instance))
                QueueRegularMap();
        }
    }

    [HarmonyPatch(typeof(AirshipStatus), nameof(AirshipStatus.SpawnPlayer))]
    private static class AirshipSpawnPatch
    {
        public static void Postfix(PlayerControl player)
        {
            if (!Active || !IsAirshipEnabled || !IsAlive(player)) return;
            Pending.Remove(player.PlayerId);
            AwaitingChoice.Add(player.PlayerId);
        }
    }

    [HarmonyPatch(typeof(CustomNetworkTransform), nameof(CustomNetworkTransform.SnapTo), new[] { typeof(Vector2), typeof(ushort) })]
    private static class AirshipChoicePatch
    {
        public static void Prefix(CustomNetworkTransform __instance, out Vector2 __state)
            => __state = __instance.transform.position;

        public static void Postfix(CustomNetworkTransform __instance, [HarmonyArgument(0)] Vector2 position, Vector2 __state)
        {
            if (!Active || !IsAirshipEnabled || !IsAlive(__instance.myPlayer)) return;
            var player = __instance.myPlayer;
            if ((!AwaitingChoice.Contains(player.PlayerId) && !SHRSpawnPositionGuard.IsAirshipWaitingPosition(__state.x, __state.y))
                || ((Vector2)player.transform.position - position).sqrMagnitude > 0.01f) return;

            var locations = ShipStatus.Instance?.TryCast<AirshipStatus>()?.SpawnInGame?.Locations;
            if (locations == null || locations.Length == 0) return;

            foreach (var location in locations)
            {
                if (((Vector2)location.Location - position).sqrMagnitude >= 0.25f) continue;
                AwaitingChoice.Remove(player.PlayerId);
                Queue(player, locations[Random.Range(0, locations.Length)].Location);
                return;
            }
        }
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    private static class ApplySpawnPatch
    {
        public static void Postfix()
        {
            if (Pending.Count == 0 || !Active || MeetingHud.Instance != null
                || ExileController.Instance != null || SHRAntiBlackout.Active
                || (!IsAirshipEnabled && PlayerControl.LocalPlayer?.CanMove != true)) return;

            float now = Time.unscaledTime;
            Completed.Clear();
            foreach (var (id, spawn) in Pending)
            {
                var player = spawn.Player;
                if (now > spawn.ExpiresAt || !IsAlive(player))
                {
                    Completed.Add(id);
                    continue;
                }
                if (now < spawn.ReadyAt || SHRRoleAssignment.IsInitializing(player) || player.NetTransform == null
                    || (player.AmOwner && (!player.CanMove || Minigame.Instance?.TryCast<SpawnInMinigame>() != null))) continue;

                Completed.Add(id);
                if (((Vector2)player.transform.position - spawn.Destination).sqrMagnitude <= 0.01f) continue;
                SHRVanillaRpcRouter.Teleport(player, spawn.Destination, force: true);
                break;
            }
            foreach (byte id in Completed)
                Pending.Remove(id);
        }
    }
}
