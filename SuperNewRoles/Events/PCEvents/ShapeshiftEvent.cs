using HarmonyLib;
using SuperNewRoles.Modules;
using SuperNewRoles.Modules.Events.Bases;

namespace SuperNewRoles.Events.PCEvents;

public class ShapeshiftEventData : IEventData
{
    public PlayerControl shapeshifter { get; }
    public PlayerControl target { get; }
    public bool animate { get; }
    public ShapeshiftEventData(PlayerControl shapeshifter, PlayerControl target, bool animate)
    {
        this.shapeshifter = shapeshifter;
        this.target = target;
        this.animate = animate;
    }
}


public class ShapeshiftEvent : EventTargetBase<ShapeshiftEvent, ShapeshiftEventData>
{
    public static bool Invoke(PlayerControl shapeshifter, PlayerControl target, bool animate)
    {
        var data = new ShapeshiftEventData(shapeshifter, target, animate);
        Instance.Awake(data);
        return true;
    }
}

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcShapeshift))]
public static class TryShapeshiftPatch
{
    public static bool Prefix(PlayerControl __instance, PlayerControl target, bool shouldAnimate)
    {
        if (Mode.ModeManager.IsMode(ModeId.SuperHostRoles) && ((ExPlayerControl)__instance)?.Role == Roles.RoleId.RemoteSheriff)
        {
            Roles.Crewmate.RemoteSheriffAbility.RpcRequestShot(__instance, target);
            return false;
        }
        if (Mode.SHRCamouflagerController.BlocksShape(__instance, target)) return false;
        if (Roles.Ability.CamouflagerAbility.SHRActive && !Mode.SHRCamouflagerController.Applying
            && AmongUsClient.Instance?.AmHost == false)
        {
            RpcCustomShapeshift(__instance, target, shouldAnimate);
            return false;
        }
        if (Mode.ModeManager.IsMode(ModeId.SuperHostRoles)) return true;
        RpcCustomShapeshift(__instance, target, shouldAnimate);
        return false;
    }
    [CustomRPC]
    public static void RpcCustomShapeshift(PlayerControl __instance, PlayerControl target, bool animate)
    {
        __instance.Shapeshift(target, animate);
    }
}
[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.Shapeshift))]
public static class ShapeshiftEventPatch
{
    public static void Postfix(PlayerControl __instance, PlayerControl targetPlayer, bool animate)
    {
        if (Mode.SHRCamouflagerController.Applying || Roles.Ability.CamouflagerAbility.SHRActive) return;
        ShapeshiftEvent.Invoke(__instance, targetPlayer, animate);
    }
}

[HarmonyPatch(typeof(AbilityButton), nameof(AbilityButton.SetFromSettings))]
internal static class AbilityButtonSetFromSettingsPatch
{
    private static bool Prefix([HarmonyArgument(0)] AbilityButtonSettings settings) => settings != null;
}
