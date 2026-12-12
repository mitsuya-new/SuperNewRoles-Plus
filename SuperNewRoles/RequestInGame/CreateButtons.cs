using HarmonyLib;
using SuperNewRoles.Modules;
using TMPro;
using UnityEngine;

namespace SuperNewRoles.RequestInGame;

public class CreateButtons
{
    public static AspectPosition button;
    public static GameObject notificationBadge;
    public static void GenerateButtons(Transform parent, Vector3 position, AspectPosition.EdgeAlignments alignment)
    {
        GameObject bugReportButton = GameObject.Instantiate(AssetManager.GetAsset<GameObject>("bugReport"), parent);
        bugReportButton.transform.localPosition = position;
        bugReportButton.transform.localScale = Vector3.one * 0.15f;
        foreach (var collider in bugReportButton.GetComponentsInChildren<Collider2D>(true)) collider.enabled = false;
        foreach (var passiveButton in bugReportButton.GetComponentsInChildren<PassiveButton>(true))
        {
            passiveButton.OnClick = new();
            passiveButton.OnMouseOver = new();
            passiveButton.OnMouseOut = new();
            passiveButton.enabled = false;
        }
        var disabledMark = GameObject.Instantiate(AssetManager.GetAsset<GameObject>("bugReportText"), bugReportButton.transform).GetComponent<TextMeshPro>();
        disabledMark.gameObject.name = "DisabledMark";
        disabledMark.gameObject.layer = bugReportButton.layer;
        disabledMark.transform.localPosition = new(0f, 0f, -1f);
        disabledMark.transform.localScale = Vector3.one;
        disabledMark.rectTransform.sizeDelta = new(4f, 4f);
        disabledMark.text = "×";
        disabledMark.color = Color.red;
        disabledMark.fontSize = 24f;
        disabledMark.enableAutoSizing = false;
        disabledMark.alignment = TextAlignmentOptions.Center;
        disabledMark.fontStyle = FontStyles.Bold;
        AspectPosition aspectPosition = bugReportButton.AddComponent<AspectPosition>();
        aspectPosition.Alignment = alignment;
        aspectPosition.DistanceFromEdge = position;
        aspectPosition.OnEnable();
        button = aspectPosition;
        notificationBadge = bugReportButton.transform.Find("badge").gameObject;
        notificationBadge.SetActive(false);
    }

    [HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start))]
    public class MainMenuManagerStartPatch
    {
        public static void Postfix(MainMenuManager __instance)
        {
            GenerateButtons(__instance.transform, new(-0.9f, 1.3f, 0f), AspectPosition.EdgeAlignments.Top);
            TextMeshPro text = GameObject.Instantiate(AssetManager.GetAsset<GameObject>("bugReportText"), __instance.transform).GetComponent<TextMeshPro>();
            text.transform.localPosition = new(1.23f, 1.715f, 0f);
            text.transform.localScale = Vector3.one * 0.15f;
            text.alignment = TextAlignmentOptions.Left;
            text.text = ModTranslation.GetString("RequestInGameButtonText");
        }
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Start))]
    public class HudManagerStartPatch
    {
        public static void Postfix(HudManager __instance)
        {
            GenerateButtons(__instance.transform, new(2.7f, 1.3f, 0f), AspectPosition.EdgeAlignments.RightTop);
        }
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.CoStartGame))]
    public class AmongUsClientStartPatch
    {
        public static void Postfix(AmongUsClient __instance)
        {
            if (button != null)
            {
                button.DistanceFromEdge = new(0.23f, 1.1f, 0f);
                button.OnEnable();
            }
        }
    }
}
