using System;
using HarmonyLib;
using Hazel;
using SuperNewRoles.CustomCosmetics;
using SuperNewRoles.Modules;

namespace SuperNewRoles.Patches;

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.HandleRpc))]
internal static class SHRModCosmeticsBlockPatch
{
    internal static bool IsCosmeticRpc(byte callId)
        => callId is (byte)RpcCalls.SetHatStr or (byte)RpcCalls.SetVisorStr
            or (byte)RpcCalls.SetSkinStr or (byte)RpcCalls.SetPetStr or (byte)RpcCalls.SetNamePlateStr;

    internal static bool ShouldBlock(bool host, bool owner, byte callId, string id)
        => host && !owner && IsCosmeticRpc(callId) && CustomCosmeticsRpc.IsModded(id);

    [HarmonyPriority(Priority.First)]
    private static bool Prefix(PlayerControl __instance, byte callId, MessageReader reader)
    {
        if (AmongUsClient.Instance?.AmHost != true || __instance == null || __instance.AmOwner
            || !IsCosmeticRpc(callId)) return true;
        var copy = MessageReader.Get(reader);
        bool blocked = false;
        try
        {
            string id = copy.ReadString();
            blocked = ShouldBlock(true, false, callId, id);
            if (!blocked)
            {
                Logger.Info($"Allowed incoming cosmetic player={__instance.PlayerId} rpc={(RpcCalls)callId} product={id}", "SHR.CosmeticsBlock");
                return true;
            }
            Logger.Info($"Blocked incoming mod cosmetic player={__instance.PlayerId} rpc={(RpcCalls)callId} product={id}", "SHR.CosmeticsBlock");
            if (callId == (byte)RpcCalls.SetVisorStr)
            {
                CustomCosmeticsRpc.SyncVisorToOthers(__instance, VisorData.EmptyId);
                Logger.Info($"Cleared blocked visor for other viewers player={__instance.PlayerId}", "SHR.CosmeticsBlock");
            }
            return false;
        }
        catch (Exception error)
        {
            Logger.Warning($"Could not inspect cosmetic rpc={(RpcCalls)callId}: {error.Message}", "SHR.CosmeticsBlock");
            return !blocked;
        }
        finally { copy.Recycle(); }
    }
}
