using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Hazel;
using InnerNet;
using SuperNewRoles.Modules;

namespace SuperNewRoles.Mode;

public static class SHRPlayerDataSync
{
    private static readonly Dictionary<byte, PlayerControl> pending = new();
    private static bool scheduled;
    private static int generation;
    private static bool serializing;
    internal static bool IsSerializingCanonical => serializing;

    internal static bool ShouldRoute(bool hostSHR, bool started, bool initial, bool capturing, bool intro, bool privateState)
        => hostSHR && started && !initial && !capturing && !intro && !privateState;

    private static void Queue(PlayerControl player)
    {
        pending[player.PlayerId] = player;
        if (scheduled) return;
        scheduled = true;
        int current = generation;
        new LateTask(() =>
        {
            if (current != generation) return;
            scheduled = false;
            var players = pending.Values.ToArray();
            pending.Clear();
            if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
                || AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started || AmongUsClient.Instance.IsGameOver
                || SHRAntiBlackout.Active) return;
            foreach (var viewer in PlayerControl.AllPlayerControls)
            {
                if (viewer?.Data == null || viewer.AmOwner || viewer.Data.Disconnected) continue;
                if (SHRPlayerOptions.IsVanillaGuest(viewer))
                    SHRMeetingChat.SendStates(viewer, players, hide: SHRMeetingChat.Active);
                else
                {
                    int id = AmongUsClient.Instance.GetClientIdFromCharacter(viewer);
                    if (id < 0) continue;
                    using var batch = new SHRGameDataBatch(AmongUsClient.Instance, id);
                    foreach (var subject in players)
                        if (subject?.Data != null && !subject.Data.Disconnected)
                            batch.Add(writer => WriteCanonical(writer, subject));
                }
            }
        }, 0f, "SHR send recipient player data");
    }

    internal static void WriteCanonical(MessageWriter writer, PlayerControl subject)
    {
        writer.StartMessage(1);
        writer.WritePacked(subject.Data.NetId);
        serializing = true;
        try { subject.Data.Serialize(writer, false); }
        finally { serializing = false; }
        writer.EndMessage();
    }

    [HarmonyPatch(typeof(NetworkedPlayerInfo), nameof(NetworkedPlayerInfo.Serialize))]
    public static class SerializePatch
    {
        [HarmonyPriority(Priority.First)]
        public static bool Prefix(NetworkedPlayerInfo __instance, bool initialState, ref bool __result)
        {
            var client = AmongUsClient.Instance;
            if (client?.AmHost == true && ModeManager.IsMode(ModeId.SuperHostRoles)
                && SHRRoleAssignment.Initializing && !initialState && !serializing && !SHRMeetingChat.IsSerializingPrivateState)
            {
                __result = false;
                return false;
            }
            if (__instance?.Object == null || __instance.Role == null || __instance.Disconnected || __instance.Object.notRealPlayer
                || !ShouldRoute(client?.AmHost == true && ModeManager.IsMode(ModeId.SuperHostRoles),
                    client?.GameState == InnerNetClient.GameStates.Started, initialState, SHRRoleAssignment.Capturing,
                    !SHRGameLifecycle.IsReady, serializing || SHRMeetingChat.IsSerializingPrivateState)) return true;
            Queue(__instance.Object);
            __instance.DirtyBits = 0U;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.CoStartGame))]
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnDisconnected))]
    public static class ClearPatch
    {
        public static void Prefix() { generation++; pending.Clear(); scheduled = false; serializing = false; }
    }
}
