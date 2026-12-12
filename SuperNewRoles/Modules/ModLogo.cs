using System.IO;
using TMPro;
using UnityEngine;

namespace SuperNewRoles.Modules;

internal static class ModLogo
{
    private static Sprite sprite;
    internal static string NameAndVersion => $"<size=130%>{UIConfig.ColorModName}</size> v{VersionInfo.VersionString}";

    internal static TextMeshPro AddLabel(GameObject target, TMP_Text template)
    {
        var text = target.AddComponent<TextMeshPro>();
        if (template != null)
        {
            text.font = template.font;
            text.fontSharedMaterial = template.fontSharedMaterial;
        }
        text.text = NameAndVersion;
        text.fontSize = 6f;
        text.enableAutoSizing = false;
        text.enableWordWrapping = false;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(12f, 2f);
        return text;
    }

    internal static Sprite GetSprite()
    {
        if (sprite != null) return sprite;
        using var stream = typeof(ModLogo).Assembly.GetManifestResourceStream("SuperNewRoles.Resources.MainMenuLogo.png");
        if (stream == null) return null;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(texture, bytes.ToArray(), true))
        {
            Object.Destroy(texture);
            return null;
        }
        texture.hideFlags = HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), texture.width / 12f);
        sprite.hideFlags = HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        return sprite;
    }
}
