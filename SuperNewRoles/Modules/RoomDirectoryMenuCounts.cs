using System;
using System.Collections;
using System.Linq;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

namespace SuperNewRoles.Modules;

public static class RoomDirectoryMenuCounts
{
    private static TextMeshPro _text;
    private static FindAGameManager _browser;
    private static string _displayText;
    private static float _nextRefresh;
    private static double _snapshotExpiresAt;
    private static bool _fetching, _hasCounts;
    private static int _generation;

    public static void Update(FindAGameManager browser)
    {
        if (!browser.gameObject.activeInHierarchy) return;
        if ((_browser != browser || !_text) && !Bind(browser)) return;
        if (_hasCounts && Time.realtimeSinceStartup >= _snapshotExpiresAt)
        {
            _hasCounts = false;
            SetText("公開ルーム:更新待ち\n試合中のルーム:更新待ち");
        }
        if (browser.TotalText && browser.TotalText != _text) browser.TotalText.enabled = false;
        if (_text.text != _displayText) _text.text = _displayText;
        if (!_fetching && !RoomDirectory.IsFetching && Time.unscaledTime >= _nextRefresh)
            FastDestroyableSingleton<ModManager>.Instance.StartCoroutine(Fetch(_generation).WrapToIl2Cpp());
    }

    private static bool Bind(FindAGameManager browser)
    {
        var translator = browser.GetComponentsInChildren<TextTranslatorTMP>(true)
            .FirstOrDefault(t => t.TargetText == StringNames.DropshipsLabel);
        var label = translator ? translator.GetComponent<TextMeshPro>() : null;
        if (!label) label = browser.GetComponentsInChildren<TextMeshPro>(true)
            .FirstOrDefault(t => t.text.Contains("ドロップシップ") || t.text.Contains("dropship", StringComparison.OrdinalIgnoreCase));
        if (!label) return false;
        _browser = browser;
        _text = label;
        if (translator) translator.enabled = false;
        _text.enabled = true;
        _text.alignment = TextAlignmentOptions.Center;
        _text.enableWordWrapping = false;
        _text.enableAutoSizing = true;
        _text.fontSizeMax = _text.fontSize;
        _text.fontSizeMin = _text.fontSize * 0.5f;
        _text.margin = Vector4.zero;
        _text.lineSpacing = 0;
        _text.paragraphSpacing = 0;
        _text.overflowMode = TextOverflowModes.Ellipsis;
        var center = _text.rectTransform.TransformPoint(_text.rectTransform.rect.center);
        SpriteRenderer frame = null;
        for (var parent = _text.transform.parent; parent != null && frame == null; parent = parent.parent)
        {
            frame = parent.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(s => s.bounds.size.x > s.bounds.size.y * 2 && s.bounds.size.y > 0 &&
                    center.x >= s.bounds.min.x && center.x <= s.bounds.max.x &&
                    center.y >= s.bounds.min.y && center.y <= s.bounds.max.y)
                .OrderBy(s => s.bounds.size.x * s.bounds.size.y).FirstOrDefault();
            if (parent == browser.transform) break;
        }
        if (frame)
        {
            var bounds = frame.bounds;
            var scale = _text.transform.lossyScale;
            _text.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _text.transform.position = new Vector3(bounds.center.x, bounds.center.y, _text.transform.position.z);
            _text.rectTransform.sizeDelta = new Vector2(bounds.size.x * 0.9f / Mathf.Abs(scale.x), bounds.size.y * 0.86f / Mathf.Abs(scale.y));
        }
        if (browser.TotalText && browser.TotalText != _text) browser.TotalText.enabled = false;
        Reset();
        return true;
    }

    public static void Reset()
    {
        _generation++;
        _nextRefresh = 0;
        _hasCounts = false;
        SetText("公開ルーム:取得中\n試合中のルーム:取得中");
    }

    private static void SetText(string text)
    {
        _displayText = text;
        if (_text) _text.text = text;
    }

    public static void AcceptSummary(string json)
    {
        var counts = RoomDirectoryProtocol.ParseSummary(json);
        SetText($"公開ルーム:{counts.PublicRooms}件\n試合中のルーム:{counts.StartedRooms}件");
        _hasCounts = true;
        _snapshotExpiresAt = Time.realtimeSinceStartup + 70;
        _nextRefresh = Time.unscaledTime + 60;
    }

    private static IEnumerator Fetch(int generation)
    {
        _fetching = true;
        var endpoint = RoomDirectory.ApiEndpoint;
        if (endpoint == null)
        {
            if (_text && !_hasCounts) SetText("公開ルーム:取得失敗\n試合中のルーム:取得失敗");
            _fetching = false;
            _nextRefresh = Time.unscaledTime + 60;
            yield break;
        }
        if (!RoomDirectory.ReadLimit.TryAcquire(endpoint, Time.realtimeSinceStartup, out int retryAfter))
        {
            _fetching = false;
            _nextRefresh = Time.unscaledTime + retryAfter;
            yield break;
        }
        var request = UnityWebRequest.Get(endpoint + "/summary");
        request.timeout = 10;
        try
        {
            yield return request.SendWebRequest();
            if (generation != _generation || !_text) yield break;
            if (request.responseCode == 429)
            {
                RoomDirectory.ReadLimit.BackOff(endpoint, Time.realtimeSinceStartup);
                if (!_hasCounts) SetText("公開ルーム:取得待ち\n試合中のルーム:取得待ち");
                yield break;
            }
            try
            {
                if (request.result != UnityWebRequest.Result.Success) throw new FormatException();
                AcceptSummary(request.downloadHandler.text);
            }
            catch (Exception)
            {
                if (!_hasCounts) SetText("公開ルーム:取得失敗\n試合中のルーム:取得失敗");
            }
        }
        finally
        {
            request.Dispose();
            _fetching = false;
            _nextRefresh = generation == _generation ? Time.unscaledTime + 60 : 0;
        }
    }
}
