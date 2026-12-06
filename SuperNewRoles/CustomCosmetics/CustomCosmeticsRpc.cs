using System;
using System.Reflection;
using AmongUs.Data;
using HarmonyLib;
using InnerNet;
using SuperNewRoles.CustomCosmetics.UI;
using SuperNewRoles.Modules;

namespace SuperNewRoles.CustomCosmetics;

internal static class CustomCosmeticsRpc
{
    private static readonly MethodInfo SetCosmetics = typeof(PlayerControlRpcExtensions)
        .GetMethod(nameof(PlayerControlRpcExtensions.RpcCustomSetCosmetics));

    internal static bool IsModded(string id)
        => id?.StartsWith(CustomCosmeticsLoader.ModdedPrefix, StringComparison.Ordinal) == true;

    internal static string WireId(string id, string emptyId) => IsModded(id) ? emptyId : id;

    private static bool SetModded(PlayerControl player, CostumeTabType type, string id)
    {
        if (!IsModded(id) || player?.Data == null) return false;
        if (type == CostumeTabType.Hat1) player.RpcSetHat(HatData.EmptyId);
        else player.RpcSetVisor(VisorData.EmptyId);
        PlayerControlRpcExtensions.RpcCustomSetCosmetics(player.PlayerId, type, id, player.Data.DefaultOutfit.ColorId);
        return true;
    }

    internal static void SyncLocalTo(PlayerControl viewer)
    {
        var client = AmongUsClient.Instance;
        var player = PlayerControl.LocalPlayer;
        if (client == null || client.GameState != InnerNetClient.GameStates.Joined
            || player?.Data == null || viewer?.Data == null || viewer.AmOwner || viewer.Data.Disconnected) return;
        int target = client.GetClientIdFromCharacter(viewer);
        if (target < 0) return;
        Send(CostumeTabType.Hat1, DataManager.Player.Customization.Hat, true);
        Send(CostumeTabType.Visor1, DataManager.Player.Customization.Visor, true);
        Send(CostumeTabType.Hat2, CustomCosmeticsSaver.CurrentHat2Id, false);
        Send(CostumeTabType.Visor2, CustomCosmeticsSaver.CurrentVisor2Id, false);

        void Send(CostumeTabType type, string id, bool moddedOnly)
        {
            if (moddedOnly && !IsModded(id)) return;
            CustomRPCManager.SendRpcTo(SetCosmetics, null,
                new object[] { player.PlayerId, type, id ?? "", player.Data.DefaultOutfit.ColorId }, target);
        }
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSetHat))]
    internal static class HatPatch
    {
        private static bool Prefix(PlayerControl __instance, [HarmonyArgument(0)] string id)
            => !SetModded(__instance, CostumeTabType.Hat1, id);
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSetVisor))]
    internal static class VisorPatch
    {
        private static bool Prefix(PlayerControl __instance, [HarmonyArgument(0)] string id)
            => !SetModded(__instance, CostumeTabType.Visor1, id);
    }

    [HarmonyPatch(typeof(NetworkedPlayerInfo.PlayerOutfit), nameof(NetworkedPlayerInfo.PlayerOutfit.Serialize))]
    internal static class OutfitPatch
    {
        private static void Prefix(NetworkedPlayerInfo.PlayerOutfit __instance, out (string Hat, string Visor) __state)
        {
            __state = (__instance.HatId, __instance.VisorId);
            __instance.HatId = WireId(__state.Hat, HatData.EmptyId);
            __instance.VisorId = WireId(__state.Visor, VisorData.EmptyId);
        }

        private static void Finalizer(NetworkedPlayerInfo.PlayerOutfit __instance, (string Hat, string Visor) __state)
        {
            __instance.HatId = __state.Hat;
            __instance.VisorId = __state.Visor;
        }
    }
}
