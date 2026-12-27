using AmongUs.GameOptions;
using HarmonyLib;
using InnerNet;

namespace SuperNewRoles.Patches;

internal static class HideAndSeekNames
{
    internal const string HiddenName = "<size=0>a";

    internal static bool Active => AmongUsClient.Instance?.GameState == InnerNetClient.GameStates.Started
        && ModHelpers.IsHnS();

    private static bool ForceShowNames(IGameOptions options)
    {
        if (options == null || options.GameMode is not (GameModes.HideNSeek or GameModes.SeekFools) ||
            options.GetBool(BoolOptionNames.ShowCrewmateNames)) return false;
        options.SetBool(BoolOptionNames.ShowCrewmateNames, true);
        return true;
    }

    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.Update))]
    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.BeginGame))]
    private static class LobbyOptionsPatch
    {
        private static void Prefix()
        {
            if (AmongUsClient.Instance?.AmHost != true || !ModHelpers.IsHnS()) return;

            var lobbyOptions = GameOptionsManager.Instance;
            var logic = GameManager.Instance?.LogicOptions;
            bool changed = ForceShowNames(lobbyOptions.CurrentGameOptions);
            changed |= ForceShowNames(lobbyOptions.GameHostOptions);
            changed |= ForceShowNames(logic?.currentGameOptions);
            if (changed) logic?.SyncOptions();
        }
    }

    [HarmonyPatch(typeof(GameOptionsFactory), nameof(GameOptionsFactory.ToBytes))]
    private static class SerializedOptionsPatch
    {
        private static void Prefix([HarmonyArgument(0)] IGameOptions options)
        {
            if (AmongUsClient.Instance?.AmHost == true) ForceShowNames(options);
        }
    }

    [HarmonyPatch(typeof(ToggleOption), nameof(ToggleOption.Toggle))]
    private static class TogglePatch
    {
        private static bool Prefix(ToggleOption __instance)
            => __instance.boolOptionName != BoolOptionNames.ShowCrewmateNames || !ModHelpers.IsHnS()
                || AmongUsClient.Instance?.AmHost != true;
    }
}
