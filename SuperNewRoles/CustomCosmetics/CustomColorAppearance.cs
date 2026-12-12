using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AmongUs.Data;
using HarmonyLib;
using InnerNet;
using SuperNewRoles.CustomOptions.Categories;
using SuperNewRoles.CustomCosmetics.CosmeticsPlayer;
using SuperNewRoles.Modules;
using SuperNewRoles.Patches;
using SuperNewRoles.Roles.Ability;
using UnityEngine;

namespace SuperNewRoles.CustomCosmetics;

internal sealed class CustomColorSyncCache
{
    private readonly Dictionary<(uint Source, uint Viewer), int> sent = new();

    internal bool NeedsUpdate(uint source, uint viewer, int color)
        => !sent.TryGetValue((source, viewer), out int previous) || previous != color;

    internal void Record(uint source, uint viewer, int color) => sent[(source, viewer)] = color;
    internal void Clear() => sent.Clear();
}

internal static class CustomColorAppearance
{
    private static readonly Dictionary<byte, (PlayerControl Player, int Color)> appearances = new();
    private static readonly Dictionary<byte, int> pendingAppearances = new();
    private static readonly CustomColorSyncCache sent = new();
    private static readonly MethodInfo SyncMethod = typeof(CustomColorAppearance).GetMethod(nameof(RpcSetAppearance));
    private static int? savedColor;
    private static float nextLobbyUpdate;
    private static string SavePath => Path.Combine(SuperNewRolesPlugin.BaseDirectory, "SaveData", "ModColor.txt");
    internal static bool PreviewVanilla;

    internal static int SelectedColor
    {
        get
        {
            if (savedColor.HasValue) return savedColor.Value;
            savedColor = -1;
            try
            {
                if (File.Exists(SavePath) && int.TryParse(File.ReadAllText(SavePath), out int value)) savedColor = value;
            }
            catch (Exception error) { Logger.Error(error, "CustomColor"); }
            return savedColor.Value;
        }
    }

    internal static int NormalizeWireColor(int requested, int fallback, int vanillaCount)
        => requested >= 0 && requested < vanillaCount ? requested
            : fallback >= 0 && fallback < vanillaCount ? fallback : 0;

    internal static int VanillaColor => NormalizeWireColor(DataManager.Player.Customization.Color, 0, (int)CustomColors.DefaultPickAbleColors);

    internal static bool IsAppearance(int color, int vanillaCount, int totalCount)
        => color >= vanillaCount && color < totalCount;

    internal static int SelectedDisplayColor => !GeneralSettingOptions.DisableModColor
        && IsAppearance(SelectedColor, (int)CustomColors.DefaultPickAbleColors, Palette.PlayerColors.Length)
            ? SelectedColor : PlayerControl.LocalPlayer?.Data?.DefaultOutfit?.ColorId ?? VanillaColor;

    internal static void PrepareCustomization()
    {
        try
        {
            int previous = DataManager.Player.Customization.Color;
            DataManager.Player.Customization.Color = (byte)NormalizeWireColor(previous, 0, (int)CustomColors.DefaultPickAbleColors);
            if (SelectedColor < 0 && IsAppearance(previous, (int)CustomColors.DefaultPickAbleColors, Palette.PlayerColors.Length))
                SaveSelection(previous);
        }
        catch (Exception error) { Logger.Error(error, "CustomColor"); }
    }

    private static void SaveSelection(int color)
    {
        savedColor = color;
        Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
        File.WriteAllText(SavePath, color.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    internal static void Select(int color)
    {
        SaveSelection(IsAppearance(color, (int)CustomColors.DefaultPickAbleColors, Palette.PlayerColors.Length) ? color : -1);
        if (color < CustomColors.DefaultPickAbleColors)
        {
            DataManager.Player.Customization.Color = (byte)color;
            PlayerControl.LocalPlayer?.CmdCheckColor((byte)color);
        }
        SyncLocal();
    }

    internal static void SelectVanilla(int color)
    {
        int wire = NormalizeWireColor(color, VanillaColor, (int)CustomColors.DefaultPickAbleColors);
        DataManager.Player.Customization.Color = (byte)wire;
        PlayerControl.LocalPlayer?.CmdCheckColor((byte)wire);
    }

    internal static int Resolve(int color)
    {
        if (PreviewVanilla || GeneralSettingOptions.DisableModColor || color >= CustomColors.DefaultPickAbleColors) return color;
        if (ExPlayerControl.ExPlayerControls.Any(p => p.GetAbility<CamouflagerAbility>()?._isCamouflaged == true)) return color;
        foreach (var entry in appearances.Values)
            if (entry.Player != null && entry.Player.Data != null && !entry.Player.Data.Disconnected
                && entry.Player.Data.DefaultOutfit.ColorId == color) return entry.Color;
        return color;
    }

    internal static void SyncLocal(PlayerControl viewer = null)
    {
        var player = PlayerControl.LocalPlayer;
        if (player?.Data == null || AmongUsClient.Instance == null) return;
        int color = GeneralSettingOptions.DisableModColor ? -1 : SelectedColor;
        Apply(player, color);
        foreach (var peer in PlayerControl.AllPlayerControls)
        {
            if (peer?.Data == null || peer.AmOwner || peer.Data.Disconnected || viewer != null && peer != viewer) continue;
            if (!SyncVersion.VersionData.IsError.TryGetValue(peer.PlayerId, out var error) || error != SyncErrorType.NotMismatch) continue;
            int target = AmongUsClient.Instance.GetClientIdFromCharacter(peer);
            if (target < 0 || !sent.NeedsUpdate(player.NetId, peer.NetId, color)) continue;
            CustomRPCManager.SendRpcTo(SyncMethod, null, new object[] { player.PlayerId, color }, target);
            sent.Record(player.NetId, peer.NetId, color);
        }
    }

    [CustomRPC]
    public static void RpcSetAppearance(byte playerId, int color)
    {
        var player = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p.PlayerId == playerId);
        if (player?.Data == null) pendingAppearances[playerId] = color;
        else
        {
            pendingAppearances.Remove(playerId);
            Apply(player, color);
        }
    }

    private static void Apply(PlayerControl player, int color)
    {
        if (IsAppearance(color, (int)CustomColors.DefaultPickAbleColors, Palette.PlayerColors.Length))
            appearances[player.PlayerId] = (player, color);
        else appearances.Remove(player.PlayerId);
        RefreshAppearance(player);
    }

    private static void RefreshAppearance(PlayerControl player)
    {
        int wireColor = player.CurrentOutfit.ColorId;
        player.RawSetColor(wireColor);
        int displayColor = Resolve(wireColor);
        player.cosmetics?.SetColor(displayColor);
        player.cosmetics?.SetColorBlindColor(wireColor);
        if (!CustomCosmeticsLayers.Exists(player.cosmetics, out var layers)) return;
        layers.hat1?.SetMaterialColor(displayColor);
        layers.hat2?.SetMaterialColor(displayColor);
        layers.visor1?.SetMaterialColor(displayColor);
        layers.visor2?.SetMaterialColor(displayColor);
    }

    private static void UpdateLobby()
    {
        var client = AmongUsClient.Instance;
        if (client == null || Time.unscaledTime < nextLobbyUpdate) return;
        nextLobbyUpdate = Time.unscaledTime + 0.5f;
        foreach (var pending in pendingAppearances.ToArray())
        {
            var player = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p.PlayerId == pending.Key);
            if (player?.Data == null) continue;
            pendingAppearances.Remove(pending.Key);
            Apply(player, pending.Value);
        }
        if (client.GameState != InnerNetClient.GameStates.Joined) return;
        SyncLocal();
        foreach (var entry in appearances.Values.ToArray())
            if (entry.Player?.Data != null && !entry.Player.Data.Disconnected && !entry.Player.AmOwner)
                RefreshAppearance(entry.Player);
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    private static class LobbyUpdatePatch
    {
        private static void Postfix() => UpdateLobby();
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameJoined))]
    private static class JoinedPatch
    {
        private static void Prefix()
        {
            appearances.Clear();
            pendingAppearances.Clear();
            sent.Clear();
            nextLobbyUpdate = 0f;
        }
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerLeft))]
    private static class LeftPatch
    {
        private static void Prefix([HarmonyArgument(0)] ClientData data)
        {
            if (data?.Character == null) return;
            appearances.Remove(data.Character.PlayerId);
            pendingAppearances.Remove(data.Character.PlayerId);
        }
    }

    [HarmonyPatch(typeof(CosmeticsLayer), nameof(CosmeticsLayer.GetColorBlindText))]
    private static class ColorNamePatch
    {
        private static bool Prefix(CosmeticsLayer __instance, ref string __result)
        {
            var player = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p?.Data != null && p.cosmetics == __instance);
            if (player == null) return true;
            int color = player.CurrentOutfit.ColorId;
            if (color < 0 || color >= CustomColors.DefaultPickAbleColors) return true;
            __result = Palette.GetColorName(color);
            return false;
        }
    }

    [HarmonyPatch(typeof(SkinLayer), nameof(SkinLayer.SetColor))]
    private static class SkinColorPatch
    {
        private static void Prefix([HarmonyArgument(0)] ref int color) => color = Resolve(color);
    }

    [HarmonyPatch]
    private static class SkinLoadPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
            => AccessTools.GetDeclaredMethods(typeof(SkinLayer)).Where(method => method.Name == nameof(SkinLayer.SetSkin)
                && method.GetParameters().Length > 1 && method.GetParameters()[1].ParameterType == typeof(int));

        private static void Prefix([HarmonyArgument(1)] ref int color) => color = Resolve(color);
    }

    [HarmonyPatch(typeof(PlayerMaterial), nameof(PlayerMaterial.SetColors), typeof(int), typeof(Renderer))]
    private static class RendererPatch
    {
        private static void Prefix([HarmonyArgument(0)] ref int color) => color = Resolve(color);
    }

    [HarmonyPatch(typeof(PlayerMaterial), nameof(PlayerMaterial.SetColors), typeof(int), typeof(Material))]
    private static class MaterialPatch
    {
        private static void Prefix([HarmonyArgument(0)] ref int color) => color = Resolve(color);
    }

    [HarmonyPatch(typeof(CamouflagerAbility), "EndCamouflage")]
    private static class CamouflageEndPatch
    {
        private static void Postfix()
        {
            foreach (var entry in appearances.Values)
                if (entry.Player != null && entry.Player.Data != null && !entry.Player.Data.Disconnected)
                    RefreshAppearance(entry.Player);
        }
    }

    [HarmonyPatch]
    private static class RequestPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PlayerControl), nameof(PlayerControl.CmdCheckColor));
            yield return AccessTools.Method(typeof(PlayerControl), nameof(PlayerControl.RpcSetColor));
        }

        private static void Prefix(PlayerControl __instance, [HarmonyArgument(0)] ref byte color)
        {
            if (!__instance.AmOwner) return;
            if (IsAppearance(color, (int)CustomColors.DefaultPickAbleColors, Palette.PlayerColors.Length)) Select(color);
            color = (byte)NormalizeWireColor(color, VanillaColor, (int)CustomColors.DefaultPickAbleColors);
            DataManager.Player.Customization.Color = color;
        }
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.ClientInitialize))]
    private static class InitializePatch
    {
        private static void Postfix(PlayerControl __instance)
        {
            if (appearances.TryGetValue(__instance.PlayerId, out var previous) && previous.Player != __instance)
                appearances.Remove(__instance.PlayerId);
            if (__instance.Data == null) return;
            if (__instance.AmOwner) SyncLocal();
            else if (pendingAppearances.Remove(__instance.PlayerId, out int color)) Apply(__instance, color);
            else if (appearances.ContainsKey(__instance.PlayerId)) RefreshAppearance(__instance);
        }
    }
}
