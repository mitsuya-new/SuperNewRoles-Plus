using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using SuperNewRoles.Patches;
using UnityEngine;

namespace SuperNewRoles.Modules;

[HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.LateUpdate))]
internal static class MainMenuStartup
{
    private static GameObject currentPopup;
    private static bool announcementsInitialized;

    private static void Postfix(MainMenuManager __instance)
    {
        if (!FastDestroyableSingleton<EOSManager>.Instance.HasFinishedLoginFlow()) return;
        if (!announcementsInitialized)
        {
            AnnounceNotificationManager.Initialize();
            announcementsInitialized = true;
        }
        if (!AnnounceNotificationManager.HasCheckedOnStartup())
            __instance.StartCoroutine(AnnounceNotificationManager.CheckForNewAnnouncementsOnStartup().WrapToIl2Cpp());
        OnboardingPopup.TryHandle(__instance, ref currentPopup);
    }
}
