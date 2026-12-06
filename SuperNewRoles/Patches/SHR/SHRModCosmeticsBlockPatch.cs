using System;
using AmongUs.InnerNet.GameDataMessages;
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

    internal static byte ReplacementSequence(byte incoming) => unchecked((byte)(incoming + 1));

    private static void ClearVisor(PlayerControl player, byte incoming)
    {
        byte sequence = ReplacementSequence(incoming);
        player.Data.UpdateVisor(VisorData.EmptyId);
        player.Data.DefaultOutfit.VisorSequenceId = sequence;
        player.SetVisor(VisorData.EmptyId, player.Data.DefaultOutfit.ColorId);
        var client = AmongUsClient.Instance;
        var writer = client.StartRpcImmediately(player.NetId, (byte)RpcCalls.SetVisorStr, SendOption.Reliable);
        new RpcSetVisorStrMessage(player.NetId, VisorData.EmptyId, sequence).SerializeRpcValues(writer);
        client.FinishRpcImmediately(writer);
        Logger.Info($"Replaced blocked visor with empty player={player.PlayerId} sequence={sequence}", "SHR.CosmeticsBlock");
    }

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
            if (callId == (byte)RpcCalls.SetVisorStr) ClearVisor(__instance, copy.ReadByte());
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
