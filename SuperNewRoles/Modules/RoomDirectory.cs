using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using InnerNet;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Networking;

namespace SuperNewRoles.Modules;

public static class RoomDirectory
{
    internal static readonly RoomDirectoryReadLimit ReadLimit = new();
    private sealed class Listing
    {
        public string Endpoint;
        public string Id = Guid.NewGuid().ToString("N");
        public string Token = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        public int GameId;
        public bool Busy;
        public float NextUpdate;
        public bool Started;
    }

    private static Listing _listing;
    private static FindAGameManager _browser;
    private static GameStartManager _lobby;
    private static readonly Dictionary<int, DirectoryRoom> Cards = new();
    private static readonly HashSet<int> WiredPrivacyButtons = new();
    private static readonly List<GameObject> Navigation = new();
    private static List<DirectoryRoom> _rooms = new();
    private static double _roomsReceivedAt, _nextRoomExpiry = double.PositiveInfinity;
    private static int _page, _generation;
    private static bool _fetching;
    internal static bool IsFetching => _fetching;
    private static float _nextFetch;
    private static string _notice = "募集停止中";
    internal static string ApiEndpoint => string.IsNullOrWhiteSpace(ConfigRoles.RoomDirectoryApi.Value)
        ? RoomDirectoryProtocol.DefaultEndpoint : RoomDirectoryProtocol.Endpoint(ConfigRoles.RoomDirectoryApi.Value);

    private static bool InLobby => AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost &&
        AmongUsClient.Instance.NetworkMode == NetworkModes.OnlineGame &&
        AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Joined;
    private static bool InSession => AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost &&
        AmongUsClient.Instance.NetworkMode == NetworkModes.OnlineGame &&
        AmongUsClient.Instance.GameState is InnerNetClient.GameStates.Joined or InnerNetClient.GameStates.Started;

    private static void Run(IEnumerator routine) => FastDestroyableSingleton<ModManager>.Instance.StartCoroutine(routine.WrapToIl2Cpp());

    public static void Tick()
    {
        if (_listing != null && (!InSession || _listing.GameId != AmongUsClient.Instance.GameId)) StopListing();
        if (_listing != null && !_listing.Busy && (Time.unscaledTime >= _listing.NextUpdate || _listing.Started != (AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started)))
            Run(Publish(_listing));
        if (_browser && _browser.gameObject.activeInHierarchy)
        {
            PruneExpiredRooms();
            if (Time.unscaledTime >= _nextFetch && !_fetching) Refresh();
        }
        if (_lobby && InLobby) UpdateLobby(_lobby);
    }

    public static void AddLobbyButton(GameStartManager manager)
    {
        StopListing();
        _lobby = manager;
        WiredPrivacyButtons.Clear();
        UpdateLobby(manager);
    }

    public static void UpdateLobby(GameStartManager manager)
    {
        if (_lobby != manager) { StopListing(); _lobby = manager; WiredPrivacyButtons.Clear(); }
        if (!InLobby) return;
        if (manager.privatePublicPanelText) manager.privatePublicPanelText.text = _notice.StartsWith("募集の登録に失敗") ? "登録失敗" : "独自募集";
        if (manager.HostPublicButton) manager.HostPublicButton.gameObject.SetActive(_listing != null);
        if (manager.HostPrivateButton) manager.HostPrivateButton.gameObject.SetActive(_listing == null);
        foreach (var button in new[] { manager.HostPublicButton, manager.HostPrivateButton })
        {
            if (!button) continue;
            if (WiredPrivacyButtons.Add(button.GetInstanceID()))
            {
                button.OnClick = new();
                button.OnClick.AddListener((UnityAction)ToggleListing);
            }
            foreach (var text in button.GetComponentsInChildren<TextMeshPro>(true))
                text.text = _listing == null ? "募集する" : "募集停止";
        }
    }

    public static void ToggleListing()
    {
        if (_listing != null) { StopListing(); return; }
        if (!InLobby) return;
        var endpoint = ApiEndpoint;
        if (endpoint == null) { Logger.Error("Room directory API URL is invalid"); return; }
        if (AmongUsClient.Instance.IsGamePublic) AmongUsClient.Instance.ChangeGamePublic(false);
        _listing = new Listing { Endpoint = endpoint, GameId = AmongUsClient.Instance.GameId };
        _notice = "募集を登録中...";
    }

    private static void StopListing()
    {
        var old = _listing;
        _listing = null;
        _notice = "募集停止中";
        SetStatus(_notice);
        if (old != null && !old.Busy) Run(Remove(old));
    }

    public static void EndSession() => StopListing();

    private static Dictionary<string, object> Snapshot()
    {
        var region = FastDestroyableSingleton<ServerManager>.Instance.CurrentRegion;
        var server = region.Servers.FirstOrDefault();
        string type = region.TranslateName switch { StringNames.ServerAS => "Asia", StringNames.ServerNA => "NorthAmerica", StringNames.ServerEU => "Europe", _ => "Custom" };
        string origin = "";
        if (type == "Custom")
        {
            origin = RoomDirectoryProtocol.Endpoint(server?.Ip);
            if (origin == null) throw new InvalidOperationException("Custom server must use HTTPS");
        }
        string name = Regex.Replace(PlayerControl.LocalPlayer.Data.PlayerName, "<[^>]*>", "");
        name = new string(name.Where(c => !char.IsControl(c) && c is not ('<' or '>')).Take(48).ToArray());
        if (string.IsNullOrWhiteSpace(name)) name = "SuperNewRoles+";
        var options = GameOptionsManager.Instance.CurrentGameOptions;
        return new Dictionary<string, object> {
            ["title"] = name, ["gameId"] = AmongUsClient.Instance.GameId,
            ["players"] = PlayerControl.AllPlayerControls.ToArray().Count(p => p && p.Data != null && !p.Data.Disconnected),
            ["maxPlayers"] = options.MaxPlayers, ["mapId"] = (int)options.MapId,
            ["port"] = (int)(server?.Port ?? 443), ["region"] = type, ["matchmaker"] = origin,
            ["modVersion"] = Statics.VersionString, ["mode"] = CustomOptions.Categories.Categories.ModeOption.ToString(),
            ["state"] = AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started ? "Started" : "Lobby"
        };
    }

    private static UnityWebRequest Write(Listing listing, string method, string body = null)
    {
        var request = new UnityWebRequest($"{listing.Endpoint}/rooms/{listing.Id}", method);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.timeout = 10;
        request.SetRequestHeader("Authorization", "Bearer " + listing.Token);
        if (body != null)
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.SetRequestHeader("Content-Type", "application/json");
        }
        return request;
    }

    private static IEnumerator Publish(Listing listing)
    {
        listing.Busy = true;
        listing.Started = AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started;
        listing.NextUpdate = Time.unscaledTime + 60f;
        UnityWebRequest request = null;
        try
        {
            try { request = Write(listing, "PUT", JsonParser.Serialize(Snapshot())); }
            catch (Exception) { _notice = "この部屋は募集できません。サーバー設定を確認してください。"; }
            if (request != null)
            {
                yield return request.SendWebRequest();
                _notice = request.result == UnityWebRequest.Result.Success ? "募集公開中（60秒ごとに更新）" : $"募集の登録に失敗しました（HTTP {request.responseCode}）";
            }
        }
        finally { request?.Dispose(); listing.Busy = false; }
        if (_listing != listing) yield return Remove(listing);
        else SetStatus(_notice);
    }

    private static IEnumerator Remove(Listing listing)
    {
        var request = Write(listing, "DELETE");
        try { yield return request.SendWebRequest(); }
        finally { request.Dispose(); }
    }

    public static void OpenBrowser(FindAGameManager browser)
    {
        if (_browser == browser) return;
        if (browser.gameContainers == null || browser.gameContainers.Length == 0) return;
        _generation++;
        _browser = browser;
        ConfigureRefreshButton(browser);
        _page = 0;
        Cards.Clear();
        Navigation.Clear();
        foreach (var card in browser.gameContainers) card.gameObject.SetActive(false);
        if (browser.modeText) browser.modeText.text = "SuperNewRoles+ 募集一覧";
        foreach (var text in browser.serverTexts) text.text = "SuperNewRoles+";
        if (browser.serverButton)
        {
            browser.serverButton.OnClick = new();
            browser.serverButton.OnClick.AddListener((UnityAction)(() => {
                var endpoint = RoomDirectoryProtocol.Endpoint(GUIUtility.systemCopyBuffer);
                if (endpoint == null) { SetStatus("別APIへ変更する場合はHTTPSのURLをコピーしてください。"); return; }
                StopListing();
                ConfigRoles.RoomDirectoryApi.Value = endpoint;
                RoomDirectoryMenuCounts.Reset();
                _generation++;
                _nextFetch = 0;
                Refresh();
            }));
        }
        AddNavigation("前へ", -1.6f, () => { _page = Math.Max(0, _page - 1); Render(); });
        AddNavigation("次へ", 1.6f, () => { if ((_page + 1) * PageSize < _rooms.Count) _page++; Render(); });
        _nextFetch = 0;
        Refresh();
    }

    public static void ConfigureRefreshButton(FindAGameManager browser)
    {
        if (!browser.refreshButton) return;
        browser.refreshButton.OnClick = new();
        browser.refreshButton.OnClick.AddListener((UnityAction)(() => Refresh(true)));
    }

    public static void CloseBrowser(FindAGameManager browser)
    {
        if (_browser != browser) return;
        _generation++;
        _browser = null;
        Cards.Clear();
        foreach (var button in Navigation) if (button) UnityEngine.Object.Destroy(button);
        Navigation.Clear();
    }

    private static int PageSize => _browser ? Math.Max(1, _browser.gameContainers.Length) : 1;

    private static void SetStatus(string text)
    {
        if (_browser && _browser.matchesFoundText) _browser.matchesFoundText.text = text;
        if (_lobby && InLobby && _listing != null && _lobby.privatePublicPanelText)
            _lobby.privatePublicPanelText.text = text.StartsWith("募集の登録に失敗") ? "登録失敗" : "独自募集";
    }

    public static void Refresh() => Refresh(false);

    public static void Refresh(bool manual)
    {
        if (!_browser || !_browser.gameObject.activeInHierarchy) return;
        if (_fetching) return;
        if (!manual && Time.unscaledTime < _nextFetch) return;
        var endpoint = ApiEndpoint;
        if (endpoint == null) { SetStatus("APIのURLが不正です。設定を確認してください。"); _nextFetch = Time.unscaledTime + 60; return; }
        if (!ReadLimit.TryAcquire(endpoint, Time.realtimeSinceStartup, out int retryAfter))
        {
            SetStatus($"更新回数の上限です。あと{retryAfter}秒お待ちください。");
            _nextFetch = Time.unscaledTime + retryAfter;
            return;
        }
        Run(Fetch(endpoint, _generation));
    }

    private static IEnumerator Fetch(string endpoint, int generation)
    {
        _fetching = true;
        double requestStartedAt = Time.realtimeSinceStartup;
        var request = UnityWebRequest.Get(endpoint + "/rooms");
        request.timeout = 10;
        try
        {
            SetStatus("部屋一覧を取得中...");
            yield return request.SendWebRequest();
            if (generation != _generation) yield break;
            if (request.responseCode == 429)
            {
                ReadLimit.BackOff(endpoint, Time.realtimeSinceStartup);
                SetStatus("更新回数の上限です。60秒ほどお待ちください。");
                yield break;
            }
            if (request.result != UnityWebRequest.Result.Success) { SetStatus($"一覧を取得できません（HTTP {request.responseCode}）"); yield break; }
            try
            {
                var json = request.downloadHandler.text;
                _rooms = RoomDirectoryProtocol.Parse(json);
                _roomsReceivedAt = requestStartedAt;
                UpdateNextExpiry();
                try { RoomDirectoryMenuCounts.AcceptSummary(json); }
                catch (FormatException) { }
                _page = 0;
                Render();
            }
            catch (Exception) { SetStatus("APIの応答を読み取れませんでした。"); }
        }
        finally { request.Dispose(); _fetching = false; _nextFetch = generation == _generation ? Time.unscaledTime + 60 : 0; }
    }

    private static void UpdateNextExpiry()
    {
        _nextRoomExpiry = _rooms.Count == 0 ? double.PositiveInfinity : _roomsReceivedAt + _rooms.Min(room => room.RemainingSeconds);
    }

    private static void PruneExpiredRooms()
    {
        double now = Time.realtimeSinceStartup;
        if (now < _nextRoomExpiry) return;
        _rooms.RemoveAll(room => room.IsExpired(now - _roomsReceivedAt));
        UpdateNextExpiry();
        _page = Math.Min(_page, Math.Max(0, (_rooms.Count - 1) / PageSize));
        Render();
    }

    private static void Render()
    {
        if (!_browser) return;
        Cards.Clear();
        foreach (var card in _browser.gameContainers) card.gameObject.SetActive(false);
        SetStatus(_rooms.Count == 0 ? "募集中の部屋はありません" : $"{_rooms.Count}部屋 / {_page + 1}ページ");
        int index = 0;
        foreach (var room in _rooms.Skip(_page * PageSize).Take(PageSize))
        {
            var card = _browser.gameContainers[index++];
            Cards[card.GetInstanceID()] = room;
            card.gameListing = new GameListing { GameId = room.GameId, HostName = room.Title, TrueHostName = room.Title,
                PlayerCount = (byte)room.Players, MaxPlayers = room.MaxPlayers, MapId = (byte)room.MapId, Port = room.Port };
            if (card.tag1) card.tag1.text = room.Title;
            if (card.tag2) card.tag2.text = $"{room.Region} / {room.Mode}";
            if (card.capacity) card.capacity.text = $"{room.Players}/{room.MaxPlayers}";
            if (card.mapBackground && room.MapId < card.mapBackgroundSprites.Length) card.mapBackground.sprite = card.mapBackgroundSprites[room.MapId];
            if (card.mapLogo && room.MapId < card.mapLogoSprites.Length) card.mapLogo.sprite = card.mapLogoSprites[room.MapId];
            card.gameObject.SetActive(true);
        }
        if (_browser.animLoad) _browser.animLoad.SetActive(false);
        if (_browser.refreshButton) _browser.refreshButton.gameObject.SetActive(true);
    }

    public static bool ClickCard(GameContainer card, bool more)
    {
        if (!Cards.TryGetValue(card.GetInstanceID(), out var room)) return false;
        if (more) SetStatus($"{room.Title} / {room.Region} / {room.ModVersion} / {room.Mode}");
        else Join(room);
        return true;
    }

    private static void Join(DirectoryRoom room)
    {
        if (room.IsExpired(Time.realtimeSinceStartup - _roomsReceivedAt))
        {
            PruneExpiredRooms();
            SetStatus("この部屋は更新が途切れたため一覧から削除されました。");
            return;
        }
        if (InLobby) { SetStatus("参加するには、現在の部屋から退出してください。"); return; }
        if (room.Players >= room.MaxPlayers) { SetStatus("この部屋は満員です。"); return; }
        if (AmongUsClient.Instance == null || AmongUsClient.Instance.GameState != InnerNetClient.GameStates.NotJoined) return;
        var manager = FastDestroyableSingleton<ServerManager>.Instance;
        IRegionInfo region;
        if (room.Region == "Custom")
            region = new StaticHttpRegionInfo(new Uri(room.Matchmaker).Host, StringNames.NoTranslation, new Uri(room.Matchmaker).Host,
                new([new("directory", room.Matchmaker, room.Port, false)])).TryCast<IRegionInfo>();
        else
        {
            var key = room.Region switch { "Asia" => StringNames.ServerAS, "NorthAmerica" => StringNames.ServerNA, _ => StringNames.ServerEU };
            region = manager.AvailableRegions.FirstOrDefault(r => r.TranslateName == key);
        }
        if (region == null) { SetStatus("サーバー地域を取得できませんでした。"); return; }
        manager.SetRegion(region);
        AmongUsClient.Instance.StartCoroutine(AmongUsClient.Instance.CoJoinOnlineGameFromCode(room.GameId, true));
    }

    private static void AddNavigation(string label, float x, Action action)
    {
        if (!_browser.refreshButton) return;
        var template = _browser.clearFilterButton ? _browser.clearFilterButton : _browser.refreshButton;
        var button = UnityEngine.Object.Instantiate(template.gameObject, _browser.refreshButton.transform.parent);
        button.name = "PlusDirectory" + label;
        button.transform.localPosition = _browser.refreshButton.transform.localPosition + new Vector3(x, 0, -0.1f);
        foreach (var text in button.GetComponentsInChildren<TextMeshPro>(true)) text.text = label;
        Attach(button, action);
        button.SetActive(true);
        Navigation.Add(button);
    }

    private static void Attach(GameObject button, Action action)
    {
        var passive = button.GetComponent<PassiveButton>() ?? button.AddComponent<PassiveButton>();
        passive.Colliders = new Collider2D[] { button.GetComponent<Collider2D>() };
        passive.OnClick = new();
        passive.OnClick.AddListener((UnityAction)(() => action()));
        passive.OnMouseOver = new();
        passive.OnMouseOut = new();
        var selected = button.transform.Find("Selected");
        if (selected)
        {
            selected.gameObject.SetActive(false);
            passive.OnMouseOver.AddListener((UnityAction)(() => selected.gameObject.SetActive(true)));
            passive.OnMouseOut.AddListener((UnityAction)(() => selected.gameObject.SetActive(false)));
        }
    }
}
