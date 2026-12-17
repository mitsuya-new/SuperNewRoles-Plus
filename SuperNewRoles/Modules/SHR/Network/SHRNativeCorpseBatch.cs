using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Hazel;
using InnerNet;
using SuperNewRoles.Modules;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SuperNewRoles.Mode;

internal sealed class SHRNativeCorpseBatch : IDisposable
{
    private static readonly HashSet<SHRNativeCorpseBatch> Active = new();
    private static readonly Queue<CorpsePlan> Pending = new();
    internal const float BodyInterval = 0.2f;
    private static float nextSpawn;
    private sealed record CorpsePlan(PlayerControl Viewer, ExPlayerControl Victim, Vector3[] Positions,
        int GameId, int ClientId, int Index, float Due);
    private readonly PlayerControl viewer;
    private readonly ExPlayerControl victim;
    private readonly Vector2 origin;
    private readonly int gameId;
    private readonly int viewerId;
    private PlayerControl dummy;
    private InnerNetObject[] components = Array.Empty<InnerNetObject>();
    private bool disposed;

    private SHRNativeCorpseBatch(PlayerControl viewer, ExPlayerControl victim, Vector3 position)
    {
        this.viewer = viewer;
        this.victim = victim;
        origin = position - victim.Player.KillAnimations[0].BodyOffset;
        gameId = AmongUsClient.Instance.GameId;
        viewerId = AmongUsClient.Instance.GetClientIdFromCharacter(viewer);
    }

    internal static int AdditionalBodies(int configuredCount) => configuredCount <= 1 ? 0 : configuredCount - 1;
    internal static void WriteGeneration(byte victimId, Action<byte> identity, Action position, Action<MurderResultFlags> murder)
    {
        identity(victimId);
        murder(MurderResultFlags.FailedError);
        position();
        murder(MurderResultFlags.DecisionByHost | MurderResultFlags.Succeeded);
        identity(254);
    }
    internal static bool IsAuthority(bool shr, bool host, bool owner) => shr ? host : owner;
    internal static bool CanGenerate(bool vanillaViewer, bool deadVictim, bool playing, bool meeting)
        => vanillaViewer && deadVictim && playing && !meeting;
    private bool Current => !disposed && AmongUsClient.Instance?.AmHost == true
        && AmongUsClient.Instance.GameId == gameId && ModeManager.IsMode(ModeId.SuperHostRoles)
        && victim?.Data != null && !victim.Data.Disconnected
        && CanGenerate(SHRPlayerOptions.IsVanillaGuest(viewer), victim?.Data?.IsDead == true,
            AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started && !AmongUsClient.Instance.IsGameOver,
            MeetingHud.Instance != null || ExileController.Instance != null);

    internal static void Create(PlayerControl viewer, ExPlayerControl victim, Vector3[] positions)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || !SHRPlayerOptions.IsVanillaGuest(viewer) || victim?.Player == null || positions == null || positions.Length == 0) return;
        var client = AmongUsClient.Instance;
        int id = client.GetClientIdFromCharacter(viewer);
        if (id < 0) return;
        Pending.Enqueue(new(viewer, victim, positions, client.GameId, id, 0, Time.unscaledTime + BodyInterval));
        Logger.Info($"Native corpse plan viewer={viewer.PlayerId} victim={victim.PlayerId} additional={positions.Length} interval={BodyInterval}", "SHR.OverKiller");
    }

    internal static float NextSpawnTime(float now, int viewers)
        => now + Math.Max(0.025f, BodyInterval / Math.Max(1, viewers));

    private static void ProcessPending()
    {
        if (Pending.Count == 0) return;
        var client = AmongUsClient.Instance;
        if (client?.AmHost != true || client.GameState != InnerNetClient.GameStates.Started || client.IsGameOver
            || !ModeManager.IsMode(ModeId.SuperHostRoles) || MeetingHud.Instance != null || ExileController.Instance != null)
        {
            Pending.Clear();
            nextSpawn = 0f;
            return;
        }
        float now = Time.unscaledTime;
        if (now < nextSpawn) return;
        for (int left = Pending.Count; left > 0; left--)
        {
            var plan = Pending.Dequeue();
            if (plan.GameId != client.GameId || !SHRPlayerOptions.IsVanillaGuest(plan.Viewer)
                || client.GetClientIdFromCharacter(plan.Viewer) != plan.ClientId
                || plan.Victim?.Player == null || plan.Victim.Data == null
                || plan.Victim.Data.Disconnected || !plan.Victim.Data.IsDead) continue;
            if (now < plan.Due)
            {
                Pending.Enqueue(plan);
                continue;
            }
            nextSpawn = NextSpawnTime(now, Pending.Count + 1);
            if (CreateOne(plan.Viewer, plan.Victim, plan.Positions[plan.Index]) && plan.Index + 1 < plan.Positions.Length)
                Pending.Enqueue(plan with { Index = plan.Index + 1, Due = now + BodyInterval });
            return;
        }
    }

    private static bool CreateOne(PlayerControl viewer, ExPlayerControl victim, Vector3 position)
    {
        var batch = new SHRNativeCorpseBatch(viewer, victim, position);
        try
        {
            if (batch.viewerId < 0) return false;
            batch.Spawn();
            Active.Add(batch);
            new LateTask(batch.Generate, 0.1f, "SHR native extra corpses");
            return true;
        }
        catch (Exception error)
        {
            batch.Dispose();
            Logger.Error($"SHR native corpse setup failed: {error}");
            return false;
        }
    }

    private MessageWriter StartMessage()
    {
        var writer = MessageWriter.Get(SendOption.Reliable);
        writer.StartMessage(Tags.GameDataTo);
        writer.Write(gameId);
        writer.WritePacked(viewerId);
        return writer;
    }

    private void Send(MessageWriter writer)
    {
        writer.EndMessage();
        if (writer.Length > 1200) throw new InvalidOperationException("SHR corpse packet exceeds 1200 bytes.");
        AmongUsClient.Instance.SendOrDisconnect(writer);
    }

    private void Spawn()
    {
        if (!Current) throw new InvalidOperationException("SHR corpse viewer or victim is unavailable.");
        var client = AmongUsClient.Instance;
        dummy = Object.Instantiate(client.PlayerPrefab, new Vector3(50f, 50f, 0f), Quaternion.identity);
        dummy.PlayerId = 254;
        dummy.isNew = false;
        dummy.notRealPlayer = true;
        dummy.CachedPlayerData = victim.Data;
        dummy.NetTransform.SnapTo(new Vector2(50f, 50f));
        client.NetIdCnt += 1U;
        var writer = StartMessage();
        try
        {
            writer.StartMessage(4);
            var spawn = client.CreateSpawnMessage(dummy, -2, SpawnFlags.None);
            components = spawn.childNetObjects.ToArray();
            spawn.SerializeValues(writer);
            foreach (var component in components)
            {
                component.DespawnOnDestroy = false;
                component.DirtyBits = 0U;
            }
            writer.EndMessage();
            if (!ModHelpers.IsCustomServer())
                foreach (var component in components)
                {
                    writer.StartMessage(4);
                    writer.WritePacked(2U);
                    writer.WritePacked(-2);
                    writer.Write((byte)SpawnFlags.None);
                    writer.WritePacked(1);
                    writer.WritePacked(component.NetId);
                    writer.StartMessage(1);
                    writer.EndMessage();
                    writer.EndMessage();
                }
            Send(writer);
        }
        finally
        {
            writer.Recycle();
            PlayerControl.AllPlayerControls.Remove(dummy);
            dummy.gameObject.SetActive(false);
        }
    }

    private void Generate()
    {
        if (!Current || dummy == null) { Dispose(); return; }
        var writer = StartMessage();
        try
        {
            WriteGeneration(victim.PlayerId, WriteIdentity, () =>
            {
                writer.StartMessage(2);
                writer.WritePacked(dummy.NetTransform.NetId);
                writer.Write((byte)RpcCalls.SnapTo);
                NetHelpers.WriteVector2(origin, writer);
                writer.Write(unchecked((ushort)(dummy.NetTransform.lastSequenceId + 128)));
                writer.EndMessage();
            }, WriteMurder);
            Send(writer);
            Logger.Debug($"Native corpse queued viewer={viewer.PlayerId} victim={victim.PlayerId} dummy={dummy.NetId} origin={origin}", "SHR.OverKiller");
            new LateTask(Dispose, 5f, "SHR corpse clone cleanup");
        }
        catch (Exception error)
        {
            Logger.Error($"SHR native corpse generation failed: {error}");
            Dispose();
        }
        finally { writer.Recycle(); }

        void WriteIdentity(byte id)
        {
            writer.StartMessage(1);
            writer.WritePacked(dummy.NetId);
            writer.Write(id);
            writer.EndMessage();
        }
        void WriteMurder(MurderResultFlags flags)
        {
            writer.StartMessage(2);
            writer.WritePacked(dummy.NetId);
            writer.Write((byte)RpcCalls.MurderPlayer);
            writer.WritePacked(dummy.NetId);
            writer.Write((int)flags);
            writer.EndMessage();
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Active.Remove(this);
        var client = AmongUsClient.Instance;
        try
        {
            if (client?.AmHost == true && client.GameId == gameId && viewer?.Data != null && !viewer.Data.Disconnected && components.Length > 0)
            {
                var writer = StartMessage();
                try
                {
                    foreach (var component in components)
                    {
                        if (component == null) continue;
                        writer.StartMessage(5);
                        writer.WritePacked(component.NetId);
                        writer.EndMessage();
                    }
                    Send(writer);
                }
                finally { writer.Recycle(); }
            }
        }
        catch (Exception error) { Logger.Error($"SHR corpse clone despawn failed: {error}"); }
        finally
        {
            foreach (var component in components)
                if (component != null && client != null)
                    try { client.RemoveNetObject(component); }
                    catch (Exception error) { Logger.Error($"SHR corpse clone cleanup failed: {error}"); }
            if (dummy != null)
            {
                PlayerControl.AllPlayerControls.Remove(dummy);
                Object.Destroy(dummy.gameObject);
                dummy = null;
            }
        }
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    public static class CleanupPatch
    {
        public static void Postfix()
        {
            ProcessPending();
            foreach (var batch in Active.ToArray())
                if (!batch.Current) batch.Dispose();
        }
    }

    private static void Clear()
    {
        Pending.Clear();
        nextSpawn = 0f;
        foreach (var batch in Active.ToArray()) batch.Dispose();
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
    public static class EndPatch { public static void Prefix() => Clear(); }

    [HarmonyPatch(typeof(InnerNetClient), nameof(InnerNetClient.HandleDisconnect))]
    public static class DisconnectPatch { public static void Prefix() => Clear(); }
}
