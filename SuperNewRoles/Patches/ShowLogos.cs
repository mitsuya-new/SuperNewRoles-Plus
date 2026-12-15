using System;
using HarmonyLib;
using SuperNewRoles.Modules;
using UnityEngine;

namespace SuperNewRoles.Patches;

// メインメニューのロゴ表示処理を担当するクラス
[HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start))]
public static class MainMenuLogos
{
    private const string DefaultBannerAssetName = "banner";
    private const string NewYearBannerAssetName = "banner_NewYear";
    private static readonly TimeSpan JstOffset = TimeSpan.FromHours(9);

    // Transform拡張メソッド：位置とスケールを同時に設定する
    /// <summary>
    /// Transformの位置とスケールを一度に設定する拡張メソッド
    /// </summary>
    /// <param name="position">ローカル座標での位置</param>
    /// <param name="scale">適用するスケール値</param>
    public static void SetPositionAndScale(this Transform transform, Vector3 position, Vector3 scale)
    {
        transform.localPosition = position;
        transform.localScale = scale;
    }
    public static void Postfix()
    {
        try
        {
            ShowModStamp();
            CreateMainMenuLogo();
        }
        catch (Exception e)
        {
            Logger.Error($"MainMenuLogos failed: {e}");
        }
    }

    private static void ShowModStamp() =>
        FastDestroyableSingleton<ModManager>.Instance.ShowModStamp();

    private static void CreateMainMenuLogo()
    {
        // アセットバンドルからロゴ画像を読み込み
        var bannerAssetName = GetBannerAssetName();
        var logo = ModLogo.GetSprite() ?? AssetManager.GetAsset<Sprite>(bannerAssetName, AssetManager.AssetBundleType.Sprite);
        // フォールバック
        if (logo == null && bannerAssetName != DefaultBannerAssetName)
        {
            logo = AssetManager.GetAsset<Sprite>(DefaultBannerAssetName, AssetManager.AssetBundleType.Sprite);
        }
        if (logo == null)
        {
            Logger.Error("ロゴ画像の読み込みに失敗しました");
            return;
        }

        // メインメニュー用ロゴオブジェクトの作成
        var logoObject = new GameObject("MainMenuLogo");
        logoObject.transform.SetPositionAndScale(
            new(1.85f, 0.5f, 0),  // 右側に配置
            Vector3.one * 0.55f  // 適切なサイズに縮小
        );

        logoObject.AddComponent<SpriteRenderer>().sprite = logo;
    }

    internal static string GetBannerAssetName() =>
        IsNewYearBannerActive() ? NewYearBannerAssetName : DefaultBannerAssetName;

    private static bool IsNewYearBannerActive()
    {
        var nowJst = DateTimeOffset.UtcNow.ToOffset(JstOffset);
        var endJst = new DateTimeOffset(nowJst.Year, 1, 7, 17, 0, 0, JstOffset);
        return nowJst <= endJst;
    }
}

// バージョン情報表示のハンドリングクラス
public static class VersionTextHandler
{
    private const string ModColor = "#a6d289";
    private const float VersionTextScale = 1.8f;
    private const float CredentialsTextScale = 2.4f;
    [HarmonyPatch(typeof(VersionShower), nameof(VersionShower.Start))]
    private static class VersionShowerPatch
    {
        static void Postfix(VersionShower __instance)
        {
            try
            {
                if (GameObject.FindObjectOfType<MainMenuManager>() == null) return;
                CreateCredentialsText(__instance);
                CreateVersionText(__instance);
            }
            catch (Exception e)
            {
                Logger.Error($"VersionShowerPatch failed: {e}");
            }
        }

        // クレジットテキスト生成処理
        /// <summary>
        /// 開発者クレジットテキストを作成し画面に表示する
        /// </summary>
        private static void CreateCredentialsText(VersionShower instance)
        {
            var credentials = GameObject.Instantiate(instance.text);
            credentials.transform.SetPositionAndScale(
                new Vector3(2, -0.55f, 0),
                Vector3.one * CredentialsTextScale
            );

            credentials.SetText(GetCredentialsText());
            credentials.alignment = TMPro.TextAlignmentOptions.Center;
            credentials.fontSize *= 0.9f;  // 文字サイズ微調整
        }

        // バージョン情報テキスト生成処理
        /// <summary>
        /// モッドのバージョン情報テキストを作成し表示する
        /// </summary>
        private static TMPro.TextMeshPro CreateVersionText(VersionShower instance)
        {
            var version = GameObject.Instantiate(instance.text);
            version.name = "SNRVersionText";
            version.transform.SetPositionAndScale(
                new Vector3(2, -1.2f, 0),  // クレジットテキストの直下
                Vector3.one * VersionTextScale
            );
            version.SetText($"{Statics.ModName} v{Statics.VersionString}");
            return version;
        }

        /// <summary>
        /// Gitブランチ情報を含むクレジットテキストを生成
        /// </summary>
        /// <returns>フォーマット済みクレジット文字列</returns>
        private static string GetCredentialsText()
        {
            // ベータ版の場合のみブランチ情報を表示
            var branchInfo = Statics.IsBeta
                ? $"\r\n<color={ModColor}>{ThisAssembly.Git.Branch}({ThisAssembly.Git.Commit})</color>"
                : "";

            return branchInfo + ModTranslation.GetString("creditsMain");
        }
    }
    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Start))]
    public static class ShowInGameLogosPatch
    {
        public static AspectPosition _aspectPosition { get; private set; }
        private static TMPro.TextMeshPro versionText;

        public static void Postfix(HudManager __instance)
        {
            var textObject = GameObject.Instantiate(__instance.roomTracker.text.gameObject, __instance.transform);
            textObject.name = "Version Text";
            textObject.layer = 5;
            GameObject.Destroy(textObject.GetComponent<RoomTracker>());
            versionText = textObject.GetComponent<TMPro.TextMeshPro>();
            versionText.fontSizeMax = 2f;
            versionText.fontSizeMin = 2f;
            versionText.fontSize = 2f;
            versionText.enableAutoSizing = false;
            versionText.autoSizeTextContainer = true;
            versionText.enableWordWrapping = false;
            _aspectPosition = textObject.AddComponent<AspectPosition>();
            _aspectPosition.parentCam = Camera.main;
            _aspectPosition.updateAlways = true;
            _aspectPosition.useGUILayout = true;
            UpdateDisplay();
            _aspectPosition.OnEnable();
        }

        internal static void UpdateDisplay()
        {
            if (versionText == null || _aspectPosition == null || AmongUsClient.Instance == null) return;
            bool started = AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started;
            string content = ModLogo.NameAndVersion;
            if (started)
            {
                if (SuperNewRoles.Mode.ModeManager.IsModeActive)
                    content += $"\n{ModTranslation.GetString("SettingMode")}:{SuperNewRoles.Mode.ModeManager.CurrentMode.ModeName}";
                _aspectPosition.Alignment = AspectPosition.EdgeAlignments.RightTop;
                _aspectPosition.DistanceFromEdge = new(4.2f, 0.35f);
                versionText.alignment = TMPro.TextAlignmentOptions.TopRight;
            }
            else
            {
                content += $"\n{ModTranslation.GetString("creditsMain")}";
                _aspectPosition.Alignment = AspectPosition.EdgeAlignments.LeftTop;
                _aspectPosition.DistanceFromEdge = new(1.85f, 0.35f);
                versionText.alignment = TMPro.TextAlignmentOptions.TopLeft;
            }
            if (versionText.text != content) versionText.SetText(content);
        }
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    private static class InGameVersionUpdatePatch
    {
        private static void Postfix() => ShowInGameLogosPatch.UpdateDisplay();
    }
}
