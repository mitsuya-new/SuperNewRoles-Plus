using System.Collections.Generic;
using AmongUs.Data;
using SuperNewRoles.CustomCosmetics.CosmeticsPlayer;
using SuperNewRoles.CustomOptions.Categories;
using SuperNewRoles.Modules;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace SuperNewRoles.CustomCosmetics.UI;

public class CustomCosmeticsColorMenu : CustomCosmeticsMenuBase<CustomCosmeticsColorMenu>
{
    private const int Columns = 10;
    private const float RowSpacing = 1.8f;
    private const float SectionSpacing = 2.6f;

    public override CustomCosmeticsMenuType MenuType => CustomCosmeticsMenuType.color;
    private GameObject colorMenu;
    private readonly List<(PassiveButton Button, GameObject Unavailable, int Color, bool Vanilla)> buttons = new();

    public override void Initialize()
    {
        var customizationMenu = PlayerCustomizationMenu.Instance;
        colorMenu = GameObject.Instantiate(AssetManager.GetAsset<GameObject>("CosmeticMenuList"), customizationMenu.transform);
        colorMenu.transform.localPosition = new Vector3(0.33f, -0.22f, -15f);
        colorMenu.transform.localScale = Vector3.one * 0.28f;
        Transform inner = colorMenu.transform.Find("LeftArea/Scroller/Inner");
        var heading = inner.Find("CategoryText").GetComponent<TextMeshPro>();
        heading.text = ModTranslation.GetString("CustomColor.VanillaHeading");
        heading.fontSize *= 0.8f;
        int vanillaCount = (int)CustomColors.DefaultPickAbleColors;
        int vanillaRows = (vanillaCount + Columns - 1) / Columns;
        float appearanceOffset = vanillaRows * RowSpacing + SectionSpacing;
        var modHeading = GameObject.Instantiate(heading, inner);
        modHeading.text = ModTranslation.GetString("CustomColor.AppearanceHeading");
        modHeading.transform.localPosition = heading.transform.localPosition + Vector3.down * appearanceOffset;
        buttons.Clear();
        for (int color = 0; color < vanillaCount; color++) AddButton(color, true, 3.1f);
        for (int color = 0; color < Palette.PlayerColors.Length; color++) AddButton(color, false, 3.1f - appearanceOffset);
        var scroller = colorMenu.GetComponentInChildren<Scroller>();
        int totalRows = vanillaRows + (Palette.PlayerColors.Length + Columns - 1) / Columns;
        scroller.ContentYBounds.max = Mathf.Max(0, (totalRows - 6) * RowSpacing + SectionSpacing);
        scroller.DragScrollSpeed = 1.4f;
        UpdateShowingColor(CustomColorAppearance.SelectedDisplayColor);
        Update();

        void AddButton(int index, bool vanilla, float startY)
        {
            GameObject button = GameObject.Instantiate(AssetManager.GetAsset<GameObject>("CosmeticColor"), inner);
            button.transform.localPosition = new Vector3(-16.6f + index % Columns * 1.732f, startY - index / Columns * RowSpacing, -15f);
            button.transform.localScale = Vector3.one * 0.6f;
            button.GetComponent<SpriteRenderer>().color = ModHelpers.TryGetIndex<Color32>(Palette.PlayerColors, index);
            button.transform.Find("Shadow").GetComponent<SpriteRenderer>().color = ModHelpers.TryGetIndex<Color32>(Palette.ShadowColors, index);
            var passive = button.AddComponent<PassiveButton>();
            passive.Colliders = new Collider2D[] { button.GetComponent<BoxCollider2D>() };
            passive.OnClick = new();
            passive.OnClick.AddListener((UnityAction)(() =>
            {
                if (vanilla) CustomColorAppearance.SelectVanilla(index);
                else CustomColorAppearance.Select(index);
                UpdateShowingColor(CustomColorAppearance.SelectedDisplayColor);
                Update();
            }));
            passive.OnMouseOver = new();
            passive.OnMouseOver.AddListener((UnityAction)(() => UpdateShowingColor(index, vanilla)));
            passive.OnMouseOut = new();
            passive.OnMouseOut.AddListener((UnityAction)(() => UpdateShowingColor(CustomColorAppearance.SelectedDisplayColor)));
            buttons.Add((passive, button.transform.Find("UnAvailable").gameObject, index, vanilla));
            ControllerManager.Instance.AddSelectableUiElement(passive);
        }
    }

    private void UpdateShowingColor(int index, bool vanilla = false)
    {
        var menu = PlayerCustomizationMenu.Instance;
        bool previous = CustomColorAppearance.PreviewVanilla;
        CustomColorAppearance.PreviewVanilla = vanilla;
        try
        {
            menu.SetItemName(Palette.GetColorName(index));
            menu.PreviewArea.SetBodyColor(index);
            menu.PreviewArea.SetPetColor(index);
            menu.PreviewArea.SetSkin(DataManager.Player.Customization.Skin, index);
            var layer = CustomCosmeticsLayers.ExistsOrInitialize(menu.PreviewArea.cosmetics);
            layer?.hat1?.SetMaterialColor(index);
            layer?.hat2?.SetMaterialColor(index);
            layer?.visor1?.SetMaterialColor(index);
            layer?.visor2?.SetMaterialColor(index);
        }
        finally { CustomColorAppearance.PreviewVanilla = previous; }
    }

    public override void Update()
    {
        int selectedVanilla = PlayerControl.LocalPlayer?.Data?.DefaultOutfit?.ColorId ?? CustomColorAppearance.VanillaColor;
        var used = new HashSet<int>();
        foreach (var player in PlayerControl.AllPlayerControls)
            if (player?.Data != null && player != PlayerControl.LocalPlayer && !player.Data.Disconnected)
                used.Add(player.Data.DefaultOutfit.ColorId);
        foreach (var entry in buttons)
        {
            bool blocked = entry.Color < CustomColors.DefaultPickAbleColors ? used.Contains(entry.Color) : GeneralSettingOptions.DisableModColor;
            entry.Unavailable.SetActive(blocked);
            entry.Button.enabled = !blocked;
            entry.Button.transform.Find("Selected")?.gameObject.SetActive(entry.Color == (entry.Vanilla ? selectedVanilla : CustomColorAppearance.SelectedDisplayColor));
        }
    }

    public override void Hide()
    {
        if (colorMenu != null) GameObject.Destroy(colorMenu);
        buttons.Clear();
    }
}
