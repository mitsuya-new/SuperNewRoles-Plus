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
        private static ProgressTracker progressBar;
        private static Vector3 defaultScale;
        private static float unscaledTextWidth;

        public static void Postfix(HudManager __instance)
        {
            var textObject = GameObject.Instantiate(__instance.roomTracker.text.gameObject, __instance.transform);
            textObject.name = "Version Text";
            textObject.layer = 5;
            GameObject.Destroy(textObject.GetComponent<RoomTracker>());
            versionText = textObject.GetComponent<TMPro.TextMeshPro>();
            defaultScale = versionText.transform.localScale;
            progressBar = __instance.GetComponentInChildren<ProgressTracker>(true);
            unscaledTextWidth = 0f;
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
            _aspectPosition.Alignment = AspectPosition.EdgeAlignments.LeftTop;
            versionText.alignment = TMPro.TextAlignmentOptions.TopLeft;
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
            }
            else
            {
                content += $"\n{ModTranslation.GetString("creditsMain")}";
            }

            Vector2 pivot = started ? new(0f, 1f) : new(0.5f, 0.5f);
            if (versionText.rectTransform.pivot != pivot)
                versionText.rectTransform.pivot = pivot;
            if (versionText.text != content || unscaledTextWidth <= 0f)
            {
                versionText.SetText(content);
                unscaledTextWidth = versionText.preferredWidth * Mathf.Abs(defaultScale.x);
            }

            if (started && _aspectPosition.parentCam is { } camera && camera != null && camera.orthographic)
                FitInTopRow(camera);
            else
            {
                _aspectPosition.DistanceFromEdge = new(1.85f, 0.35f);
                versionText.transform.localScale = defaultScale;
            }
        }

        private static void FitInTopRow(Camera camera)
        {
            const float gap = 0.1f;
            float width = 2f * camera.orthographicSize * camera.aspect;
            float left = width * 0.46f;
            if (progressBar != null && progressBar.TileParent != null && progressBar.TileParent.isVisible)
            {
                float barRight = camera.WorldToViewportPoint(progressBar.TileParent.bounds.max).x * width;
                left = ModHelpers.IsHnS() ? Mathf.Max(left, barRight) : barRight;
            }

            float right = width * 0.63f;
            var helpButton = SuperNewRoles.HelpMenus.HelpMenusHudManagerStartPatch.helpMenuButton;
            if (helpButton != null && helpButton.TryGetComponent<Collider2D>(out var collider) && collider.enabled)
                right = camera.WorldToViewportPoint(collider.bounds.min).x * width;

            float availableWidth = right - left - 2f * gap;
            if (availableWidth <= 0f)
            {
                _aspectPosition.DistanceFromEdge = new(0.17f, 0.05f);
                versionText.transform.localScale = defaultScale * Mathf.Min(1f, width * 0.36f / unscaledTextWidth);
                return;
            }

            _aspectPosition.DistanceFromEdge = new(left + gap, 0.05f);
            float parentScale = Mathf.Abs(versionText.transform.parent.lossyScale.x);
            float scale = Mathf.Min(1f, availableWidth / (unscaledTextWidth * parentScale));
            versionText.transform.localScale = defaultScale * scale;
        }
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    private static class InGameVersionUpdatePatch
    {
        private static void Postfix() => ShowInGameLogosPatch.UpdateDisplay();
    }
}
