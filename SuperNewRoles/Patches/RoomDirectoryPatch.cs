using HarmonyLib;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using SuperNewRoles.Modules;

namespace SuperNewRoles.Patches;

[HarmonyPatch(typeof(FindAGameManager), nameof(FindAGameManager.Start))]
public static class RoomDirectoryOpenPatch
{
    public static void Postfix(FindAGameManager __instance)
    {
        RoomDirectory.OpenBrowser(__instance);
        RoomDirectory.ConfigureRefreshButton(__instance);
    }
}

[HarmonyPatch(typeof(FindAGameManager), nameof(FindAGameManager.RefreshList))]
public static class RoomDirectoryRefreshPatch
{
    public static bool Prefix(FindAGameManager __instance)
    {
        RoomDirectory.OpenBrowser(__instance);
        RoomDirectory.Refresh();
        return false;
    }
}

[HarmonyPatch(typeof(FindAGameManager), nameof(FindAGameManager.RefreshListCo))]
public static class RoomDirectoryRefreshCoroutinePatch
{
    public static bool Prefix(FindAGameManager __instance, ref Il2CppSystem.Collections.IEnumerator __result)
    {
        RoomDirectory.OpenBrowser(__instance);
        RoomDirectory.Refresh();
        __result = Empty().WrapToIl2Cpp();
        return false;
    }

    private static System.Collections.IEnumerator Empty() { yield break; }
}

[HarmonyPatch(typeof(FindAGameManager), nameof(FindAGameManager.HandleList))]
public static class RoomDirectoryIgnoreOfficialResultsPatch
{
    public static bool Prefix() => false;
}

[HarmonyPatch(typeof(FindAGameManager), nameof(FindAGameManager.OnDestroy))]
public static class RoomDirectoryClosePatch
{
    public static void Prefix(FindAGameManager __instance) => RoomDirectory.CloseBrowser(__instance);
}

[HarmonyPatch(typeof(FindAGameManager), nameof(FindAGameManager.Update))]
public static class RoomDirectoryBrowserTickPatch
{
    public static void Postfix(FindAGameManager __instance)
    {
        RoomDirectory.OpenBrowser(__instance);
        RoomDirectory.Tick();
        RoomDirectoryMenuCounts.Update(__instance);
    }
}

[HarmonyPatch(typeof(GameContainer), nameof(GameContainer.OnClick))]
public static class RoomDirectoryCardPatch
{
    public static bool Prefix(GameContainer __instance) => !RoomDirectory.ClickCard(__instance, false);
}

[HarmonyPatch(typeof(GameContainer), nameof(GameContainer.ClickMore))]
public static class RoomDirectoryCardMorePatch
{
    public static bool Prefix(GameContainer __instance) => !RoomDirectory.ClickCard(__instance, true);
}

[HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.LateUpdate))]
public static class RoomDirectoryMenuPatch
{
    public static void Postfix() => RoomDirectory.Tick();
}

[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class RoomDirectoryTickPatch
{
    public static void Postfix() => RoomDirectory.Tick();
}

[HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.Start))]
public static class RoomDirectoryLobbyPatch
{
    public static void Postfix(GameStartManager __instance) => RoomDirectory.AddLobbyButton(__instance);
}

[HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.Update))]
public static class RoomDirectoryLobbyUpdatePatch
{
    public static void Postfix(GameStartManager __instance)
    {
        RoomDirectory.UpdateLobby(__instance);
        RoomDirectory.Tick();
    }
}

[HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.MakePublic))]
public static class RoomDirectoryPublishPatch
{
    public static bool Prefix() { RoomDirectory.ToggleListing(); return false; }
}

[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
public static class RoomDirectoryEndPatch
{
    public static void Prefix() => RoomDirectory.EndSession();
}
