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

internal sealed class SHRPetValueCache
{
    private readonly Dictionary<uint, string> values = new();
    internal string Get(uint subject) => values.TryGetValue(subject, out var pet) ? pet : "";
    internal string GetOrInitialize(uint subject, Func<string> read)
    {
        if (values.TryGetValue(subject, out var pet)) return pet;
        values[subject] = pet = read() ?? "";
        return pet;
    }
    internal void Record(uint subject, string pet) => values[subject] = pet ?? "";
    internal void Clear() => values.Clear();
}

public static class SHRPets
{
    private const string DefaultPet = "pet_test";
    private static readonly Dictionary<byte, (PlayerControl Player, string Original)> Granted = new();
    private static readonly SHRPetViewCache Sent = new();
    private static readonly SHRPetValueCache CurrentPets = new();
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
            string original = CurrentPets.GetOrInitialize(player.NetId, () => player.Data.DefaultOutfit.PetId);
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
        CurrentPets.Record(player.NetId, pet);
        player.RpcSetPet(pet);
        player.Data.UpdatePet(pet);
        player.SetPet(pet, player.Data.DefaultOutfit.ColorId);
    }

    private static string RealPet(PlayerControl player) => SHRCamouflagerController.OriginalPet(player) ?? "";

    internal static string CurrentPet(PlayerControl player) => player == null ? "" : CurrentPets.Get(player.NetId);

    private static void ObservePet(PlayerControl player, string pet)
    {
        if (player == null) return;
        if (player.CurrentOutfitType == PlayerOutfitType.Default || SHRCamouflagerController.Applying)
            CurrentPets.Record(player.NetId, pet);
        Invalidate(player);
    }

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
        private readonly NetworkedPlayerInfo data;
        private readonly Il2CppSystem.Collections.Generic.Dictionary<PlayerOutfitType, NetworkedPlayerInfo.PlayerOutfit> original;

        internal PetSerializationScope(PlayerControl subject, PlayerControl viewer)
        {
            string pet = PetForViewer(subject == viewer, RealPet(subject));
            data = subject.Data;
            original = data.Outfits;
            var replacements = new Il2CppSystem.Collections.Generic.Dictionary<PlayerOutfitType, NetworkedPlayerInfo.PlayerOutfit>();
            foreach (var entry in original)
            {
                var outfit = entry.Value;
                if (outfit == null) { replacements[entry.Key] = null; continue; }
                replacements[entry.Key] = new NetworkedPlayerInfo.PlayerOutfit
                {
                    PlayerName = outfit.PlayerName, ColorId = outfit.ColorId,
                    HatId = outfit.HatId, SkinId = outfit.SkinId, VisorId = outfit.VisorId,
                    NamePlateId = outfit.NamePlateId, PetId = pet,
                    HatSequenceId = outfit.HatSequenceId, PetSequenceId = outfit.PetSequenceId,
                    SkinSequenceId = outfit.SkinSequenceId, VisorSequenceId = outfit.VisorSequenceId,
                    NamePlateSequenceId = outfit.NamePlateSequenceId
                };
            }
            data.Outfits = replacements;
        }

        public void Dispose()
        {
            data.Outfits = original;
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
                    && CurrentPet(entry.Player) == DefaultPet)
                {
                    CurrentPets.Record(entry.Player.NetId, entry.Original);
                    entry.Player.RpcSetPet(entry.Original ?? "");
                }
        Granted.Clear();
        if (restoreVisibility && AmongUsClient.Instance?.AmHost == true)
            foreach (var player in PlayerControl.AllPlayerControls)
                if (player?.Data != null && !player.Data.Disconnected)
                {
                    SetPetImmediately(player, CurrentPet(player));
                    player.cosmetics?.SetPetVisible(true);
                }
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    public static class UpdatePatch { public static void Postfix() => Update(); }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.SetPet), new[] { typeof(string), typeof(int) })]
    public static class PetPatch { public static void Postfix(PlayerControl __instance, string petId) => ObservePet(__instance, petId); }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameJoined))]
    public static class JoinedPatch
    {
        public static void Prefix()
        {
            active = false;
            Granted.Clear();
            Sent.Clear();
            CurrentPets.Clear();
        }
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.Shapeshift))]
    public static class ShapePatch { public static void Postfix(PlayerControl __instance) => Invalidate(__instance); }

}
