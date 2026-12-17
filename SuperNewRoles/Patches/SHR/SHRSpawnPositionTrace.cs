using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AmongUs.GameOptions;
using HarmonyLib;
using InnerNet;
using SuperNewRoles.Modules;
using UnityEngine;

namespace SuperNewRoles.Mode;

internal static class SHRSpawnPositionTrace
{
    private sealed record Position(PlayerControl Player, Vector2 Value);
    private readonly record struct LocalView(bool Intro, bool SpawnPicker, bool Meeting, bool Exile,
        bool DarkOverlay, bool CanMove, bool Waiting, bool Disconnected);
    private static readonly Dictionary<byte, Position> Positions = new();
    private static int game;
    private static int localGame;
    private static LocalView? previousLocalView;

    private static bool Active => AmongUsClient.Instance?.AmHost == true
        && ModeManager.IsMode(ModeId.SuperHostRoles)
        && AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started && !AmongUsClient.Instance.IsGameOver
        && GameOptionsManager.Instance?.CurrentGameOptions?.MapId == 4;

    private static string Context(PlayerControl player)
        => $"t={Time.unscaledTime:F2} player={player.PlayerId} role={((ExPlayerControl)player)?.Role} native={player.Data?.Role?.Role}"
            + $" dead={player.Data?.IsDead} meeting={MeetingHud.Instance != null} exile={ExileController.Instance != null}"
            + $" blackout={SHRAntiBlackout.Active} initializing={SHRRoleAssignment.IsInitializing(player)}"
            + $" vent={player.inVent} ladder={player.onLadder} platform={player.inMovingPlat} moveable={player.moveable}"
            + $" sequence={player.NetTransform?.lastSequenceId} recent=[{SHRTransportTrace.PositionContext(player.NetId)}]";

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    internal static class UpdatePatch
    {
        [HarmonyPriority(Priority.First)]
        public static void Postfix(HudManager __instance)
        {
            TraceLocalView(__instance);
            if (!Active) { Positions.Clear(); return; }
            if (game != AmongUsClient.Instance.GameId) { Positions.Clear(); game = AmongUsClient.Instance.GameId; }
            foreach (var player in PlayerControl.AllPlayerControls)
            {
                if (player?.Data == null || player.Data.Disconnected || player.notRealPlayer) continue;
                Vector2 position = player.transform.position;
                if (Positions.TryGetValue(player.PlayerId, out var previous) && previous.Player == player
                    && !SHRSpawnPositionGuard.IsAirshipWaitingPosition(previous.Value.x, previous.Value.y)
                    && SHRSpawnPositionGuard.IsAirshipWaitingPosition(position.x, position.y))
                    Logger.Warning($"Entered initial waiting area from={previous.Value} to={position} {Context(player)}", "SHR.Position");
                Positions[player.PlayerId] = new(player, position);
            }
        }
    }

    private static void TraceLocalView(HudManager hud)
    {
        var client = AmongUsClient.Instance;
        var player = PlayerControl.LocalPlayer;
        var options = GameOptionsManager.Instance?.CurrentGameOptions;
        if (client == null || client.GameState != InnerNetClient.GameStates.Started || client.IsGameOver
            || !ModeManager.IsMode(ModeId.SuperHostRoles) || player?.Data == null || options == null)
        {
            previousLocalView = null;
            return;
        }

        byte map = options.MapId;
        Vector2 position = player.transform.position;
        var overlay = hud.FullScreen;
        var view = new LocalView(hud.IsIntroDisplayed, Minigame.Instance?.TryCast<SpawnInMinigame>() != null,
            MeetingHud.Instance != null, ExileController.Instance != null,
            overlay != null && overlay.enabled && overlay.gameObject.activeInHierarchy
                && overlay.color.a >= 0.9f && overlay.color.maxColorComponent <= 0.15f,
            player.CanMove, map == (byte)MapNames.Airship && SHRSpawnPositionGuard.IsAirshipWaitingPosition(position.x, position.y),
            player.Data.Disconnected);
        if (localGame == client.GameId && previousLocalView == view) return;
        localGame = client.GameId;
        previousLocalView = view;
        Logger.Info($"t={Time.unscaledTime:F2} host={client.AmHost} map={map} local={player.PlayerId} position={position} {view}", "SHR.LocalView");
    }

    [HarmonyPatch(typeof(CustomNetworkTransform), nameof(CustomNetworkTransform.SnapTo), new[] { typeof(Vector2), typeof(ushort) })]
    internal static class SnapPatch
    {
        public static void Prefix(CustomNetworkTransform __instance, [HarmonyArgument(0)] Vector2 position, [HarmonyArgument(1)] ushort sequenceId)
        {
            if (!Active || __instance.myPlayer?.Data == null
                || !SHRSpawnPositionGuard.IsAirshipWaitingPosition(position.x, position.y)) return;
            Vector2 previous = __instance.transform.position;
            if (SHRSpawnPositionGuard.IsAirshipWaitingPosition(previous.x, previous.y)) return;
            string caller = string.Join(" <- ", new StackTrace(1, false).GetFrames().Take(8)
                .Select(frame => frame.GetMethod()).Where(method => method != null)
                .Select(method => method.DeclaringType?.FullName + "." + method.Name));
            Logger.Warning($"SnapTo waiting area requested from={previous} to={position} requestedSequence={sequenceId} {Context(__instance.myPlayer)} callers=[{caller}]", "SHR.Position");
        }
    }

    [HarmonyPatch(typeof(AirshipStatus), nameof(AirshipStatus.SpawnPlayer))]
    internal static class SpawnPatch
    {
        public static void Prefix(PlayerControl player, bool initialSpawn)
        {
            if (Active && player?.Data != null)
                Logger.Info($"Airship SpawnPlayer initial={initialSpawn} {Context(player)}", "SHR.Position");
        }
    }
}
