using System;
using System.Collections.Generic;
using System.Linq;
using AmongUs.InnerNet.GameDataMessages;
using HarmonyLib;
using Hazel;
using InnerNet;
using SuperNewRoles.Modules;
using UnityEngine;

namespace SuperNewRoles.Mode;

internal sealed class SHRPetViewCache
{
    private readonly Dictionary<(uint Subject, uint Viewer), string> sent = new();
    internal bool NeedsUpdate(uint subject, uint viewer, string pet)
        => !sent.TryGetValue((subject, viewer), out var previous) || previous != pet;
    internal void Record(uint subject, uint viewer, string pet) => sent[(subject, viewer)] = pet;
    internal void Invalidate(uint subject)
    {
        foreach (var key in sent.Keys.Where(key => key.Subject == subject).ToArray()) sent.Remove(key);
    }
    internal void Clear() => sent.Clear();
}

public static class SHRPets
{
    private const string DefaultPet = "pet_test";
    private static readonly Dictionary<byte, (PlayerControl Player, string Original)> Granted = new();
    private static readonly SHRPetViewCache Sent = new();
    private static bool active;
    private static float nextUpdate;

    internal static string PetForViewer(bool isSelf, string petId) => isSelf ? petId ?? "" : "";

    internal static bool NeedsPet(string petId)
        => string.IsNullOrEmpty(petId) || petId.ToLowerInvariant() is "pet_emptypet" or "pet_enmptypet" or "pet_empty" or "pet_none" or "none";

    internal static void GiveMissingPets()
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)) return;
        Granted.Clear();
        foreach (var player in PlayerControl.AllPlayerControls)
        {
            if (player?.Data == null || player.Data.Disconnected) continue;
            string original = player.Data.DefaultOutfit.PetId;
            if (!NeedsPet(original)) continue;
            Granted[player.PlayerId] = (player, original);
            SetPetImmediately(player, DefaultPet);
            Logger.Info($"Granted default pet player={player.PlayerId}", "SHR.Pets");
        }
        active = true;
        Sent.Clear();
        nextUpdate = 0f;
        Update();
    }

    private static void SetPetImmediately(PlayerControl player, string pet)
    {
        player.RpcSetPet(pet);
        player.Data.UpdatePet(pet);
        player.SetPet(pet, player.Data.DefaultOutfit.ColorId);
    }

    private static string RealPet(PlayerControl player) => SHRCamouflagerController.OriginalPet(player) ?? "";

    internal static void Invalidate(PlayerControl player)
    {
        if (!active || AmongUsClient.Instance?.AmHost != true || player == null) return;
        Sent.Invalidate(player.NetId);
        nextUpdate = Mathf.Min(nextUpdate, Time.unscaledTime + 0.15f);
    }

    private static void WritePet(MessageWriter writer, PlayerControl subject, PlayerControl viewer, byte sequence)
    {
        string pet = PetForViewer(subject == viewer, RealPet(subject));
        new RpcSetPetStrMessage(subject.NetId, pet, sequence).SerializeRpcValues(writer);
        Sent.Record(subject.NetId, viewer.NetId, pet);
    }

    internal static void AppendPetState(MessageWriter writer, PlayerControl subject, PlayerControl viewer)
    {
        if (!active) return;
        string pet = PetForViewer(subject == viewer, RealPet(subject));
        if (!Sent.NeedsUpdate(subject.NetId, viewer.NetId, pet)) return;
        writer.StartMessage((byte)GameDataTypes.RpcFlag);
        writer.WritePacked(subject.NetId);
        writer.Write((byte)RpcCalls.SetPetStr);
        WritePet(writer, subject, viewer, subject.GetNextRpcSequenceId(RpcCalls.SetPetStr));
        writer.EndMessage();
    }

    internal static IDisposable SerializeForViewer(PlayerControl subject, PlayerControl viewer)
        => active && subject?.Data != null ? new PetSerializationScope(subject, viewer) : null;

    private sealed class PetSerializationScope : IDisposable
    {
        private readonly List<(NetworkedPlayerInfo.PlayerOutfit Outfit, string Pet)> originals = new();

        internal PetSerializationScope(PlayerControl subject, PlayerControl viewer)
        {
            string pet = PetForViewer(subject == viewer, RealPet(subject));
            var seen = new HashSet<IntPtr>();
            foreach (var outfit in subject.Data.Outfits.Values)
            {
                if (outfit == null || !seen.Add(outfit.Pointer)) continue;
                originals.Add((outfit, outfit.PetId));
                outfit.PetId = pet;
            }
        }

        public void Dispose()
        {
            foreach (var original in originals) original.Outfit.PetId = original.Pet;
        }
    }

    private static void Update()
    {
        var client = AmongUsClient.Instance;
        if (client == null || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || client.GameState != InnerNetClient.GameStates.Started || client.IsGameOver) return;
        foreach (var player in PlayerControl.AllPlayerControls)
            if (player != null && !player.AmOwner) player.cosmetics?.SetPetVisible(false);
        if (!client.AmHost || !active || Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + 0.5f;
        var sequences = new Dictionary<byte, byte>();
        foreach (var viewer in PlayerControl.AllPlayerControls)
        {
            if (viewer?.Data == null || viewer.Data.Disconnected || viewer.AmOwner) continue;
            int id = client.GetClientIdFromCharacter(viewer);
            if (id < 0) continue;
            using var batch = new SHRGameDataBatch(client, id);
            foreach (var subject in PlayerControl.AllPlayerControls)
            {
                if (subject?.Data == null || subject.Data.Disconnected) continue;
                string pet = PetForViewer(subject == viewer, RealPet(subject));
                if (!Sent.NeedsUpdate(subject.NetId, viewer.NetId, pet)) continue;
                if (!sequences.TryGetValue(subject.PlayerId, out var sequence))
                    sequences[subject.PlayerId] = sequence = subject.GetNextRpcSequenceId(RpcCalls.SetPetStr);
                batch.Add(writer =>
                {
                    writer.StartMessage((byte)GameDataTypes.RpcFlag);
                    writer.WritePacked(subject.NetId);
                    writer.Write((byte)RpcCalls.SetPetStr);
                    WritePet(writer, subject, viewer, sequence);
                    writer.EndMessage();
                });
            }
        }
    }

    internal static void Restore()
    {
        bool restoreVisibility = active;
        active = false;
        Sent.Clear();
        if (AmongUsClient.Instance?.AmHost == true)
            foreach (var entry in Granted.Values)
                if (entry.Player?.Data != null && !entry.Player.Data.Disconnected
                    && entry.Player.Data.DefaultOutfit.PetId == DefaultPet)
                    entry.Player.RpcSetPet(entry.Original ?? "");
        Granted.Clear();
        if (restoreVisibility && AmongUsClient.Instance?.AmHost == true)
            foreach (var player in PlayerControl.AllPlayerControls)
                if (player?.Data != null && !player.Data.Disconnected)
                {
                    SetPetImmediately(player, player.Data.DefaultOutfit.PetId ?? "");
                    player.cosmetics?.SetPetVisible(true);
                }
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    public static class UpdatePatch { public static void Postfix() => Update(); }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.SetPet), new[] { typeof(string), typeof(int) })]
    public static class PetPatch { public static void Postfix(PlayerControl __instance) => Invalidate(__instance); }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.Shapeshift))]
    public static class ShapePatch { public static void Postfix(PlayerControl __instance) => Invalidate(__instance); }

}
