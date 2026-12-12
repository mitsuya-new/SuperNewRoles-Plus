using System.Collections.Generic;
using System.Linq;
using Hazel;
using InnerNet;
using SuperNewRoles.Modules;
using UnityEngine;

namespace SuperNewRoles.Mode;

internal sealed class SHRPositionSyncWindow
{
    internal const float Interval = 0.1f;
    internal const float Heartbeat = 1f;
    private bool initialized;
    private float sentAt;
    private float sentX;
    private float sentY;

    internal void Reset() => initialized = false;

    internal bool TrySend(float now, float x, float y)
    {
        float elapsed = now - sentAt;
        float dx = x - sentX, dy = y - sentY;
        if (initialized && elapsed >= 0f && (elapsed < Interval - 0.00001f
            || dx * dx + dy * dy < 0.0001f && elapsed < Heartbeat)) return false;
        initialized = true;
        sentAt = now;
        sentX = x;
        sentY = y;
        return true;
    }
}

internal static class SHRCarriedPositionSync
{
    internal static bool CorrectSourceForViewer(bool sourceOwner, bool connected, bool realPlayer)
        => !sourceOwner && connected && realPlayer;

    internal static void FollowLocally(ExPlayerControl target, Vector2 position)
    {
        if (target?.NetTransform == null) return;
        target.NetTransform.SnapTo(position, target.NetTransform.lastSequenceId);
        target.MyPhysics.body.velocity = Vector2.zero;
    }

    internal static void Follow(ExPlayerControl source, IEnumerable<ExPlayerControl> held, SHRPositionSyncWindow window)
    {
        var client = AmongUsClient.Instance;
        if (client?.AmHost != true || source?.Data == null || source.NetTransform == null) return;
        var targets = held.Where(p => p?.Data != null && p.IsAlive() && !p.Data.Disconnected && p != source).ToArray();
        if (targets.Length == 0) { window.Reset(); return; }
        Vector2 position = source.transform.position;
        foreach (var target in targets) FollowLocally(target, position);
        if (!window.TrySend(Time.unscaledTime, position.x, position.y)) return;

        ushort sourceSequence = unchecked((ushort)(source.NetTransform.lastSequenceId + 1));
        using (var batch = new SHRGameDataBatch(client, -1, SendOption.None))
            foreach (var target in targets) AddTarget(batch, target, position);

        foreach (var viewer in PlayerControl.AllPlayerControls)
        {
            if (viewer?.Data == null || viewer.AmOwner || !CorrectSourceForViewer(viewer.OwnerId == source.Player.OwnerId,
                !viewer.Data.Disconnected, !viewer.notRealPlayer)) continue;
            int recipient = client.GetClientIdFromCharacter(viewer);
            if (recipient < 0) continue;
            using var batch = new SHRGameDataBatch(client, recipient, SendOption.None);
            batch.Add(writer => WriteSnap(writer, source, position, sourceSequence));
        }
    }

    internal static void Fly(ExPlayerControl target, Vector2 position, SHRPositionSyncWindow window)
    {
        FollowLocally(target, position);
        if (!window.TrySend(Time.unscaledTime, position.x, position.y)) return;
        using var batch = new SHRGameDataBatch(AmongUsClient.Instance, -1, SendOption.None);
        AddTarget(batch, target, position);
    }

    private static void AddTarget(SHRGameDataBatch batch, ExPlayerControl target, Vector2 position)
    {
        var net = target.NetTransform;
        net.SnapTo(position, unchecked((ushort)(net.lastSequenceId + 128)));
        ushort sequence = unchecked((ushort)(net.lastSequenceId + 2));
        batch.Add(writer => WriteSnap(writer, target, position, sequence));
    }

    private static void WriteSnap(MessageWriter writer, ExPlayerControl player, Vector2 position, ushort sequence)
    {
        writer.StartMessage(2);
        writer.WritePacked(player.NetTransform.NetId);
        writer.Write((byte)RpcCalls.SnapTo);
        NetHelpers.WriteVector2(position, writer);
        writer.Write(sequence);
        writer.EndMessage();
    }
}
