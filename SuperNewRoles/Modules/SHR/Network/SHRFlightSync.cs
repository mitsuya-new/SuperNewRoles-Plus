using Hazel;
using InnerNet;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles.CrewMate;
using UnityEngine;

namespace SuperNewRoles.Mode;

internal sealed class SHRFlightFrames
{
    internal const float Duration = 2f;
    private const float SyncInterval = 0.5f;
    internal const int MaximumFrames = (int)(Duration / SyncInterval) - 1;
    private int sent;

    internal void Reset() => sent = 0;

    internal bool Advance(float elapsed)
    {
        if (!float.IsFinite(elapsed) || elapsed < SyncInterval) return false;
        if (elapsed >= Duration)
        {
            sent = MaximumFrames;
            return false;
        }

        int frame = (int)(elapsed / SyncInterval);
        if (frame <= sent) return false;
        sent = frame;
        return true;
    }
}

internal static class SHRFlightSync
{
    internal static bool IsFlying(ExPlayerControl player)
        => player?.GetAbility<PteranodonAbility>()?.IsFlyingSHR == true;

    internal static void Send(ExPlayerControl player, Vector2 position)
    {
        var client = AmongUsClient.Instance;
        if (client?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || client.GameState != InnerNetClient.GameStates.Started || client.IsGameOver
            || player?.Data == null || player.Data.Disconnected || player.Data.IsDead) return;
        var net = player.NetTransform;
        net.SnapTo(position, unchecked((ushort)(net.lastSequenceId + 128)));
        ushort sequence = unchecked((ushort)(net.lastSequenceId + 2));
        foreach (var viewer in PlayerControl.AllPlayerControls)
        {
            if (!SHRPlayerOptions.IsVanillaGuest(viewer)) continue;
            int clientId = client.GetClientIdFromCharacter(viewer);
            if (clientId < 0) continue;
            var writer = client.StartRpcImmediately(net.NetId, (byte)RpcCalls.SnapTo, SendOption.Reliable, clientId);
            NetHelpers.WriteVector2(position, writer);
            writer.Write(sequence);
            client.FinishRpcImmediately(writer);
        }
    }
}
