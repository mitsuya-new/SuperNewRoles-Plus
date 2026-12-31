#if DEBUG
using System;
using System.Linq;
using SuperNewRoles.Mode;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace SuperNewRoles.Patches;

internal static class DebugRoleMenu
{
    private const int Rows = 6;
    private const int Columns = 5;
    private const int PageSize = Rows * Columns;
    private static readonly AssignedTeamType[] Teams =
        [AssignedTeamType.Crewmate, AssignedTeamType.Impostor, AssignedTeamType.Neutral];
    private static GameObject menu;
    private static byte? playerId;
    private static int page;
    private static AssignedTeamType selectedTeam;
    private static GameObject buttonTemplate;
    private static GameObject content;

    private static bool CanOpen => AmongUsClient.Instance?.AmHost == true && AmongUsClient.Instance.IsGameStarted
        && !AmongUsClient.Instance.IsGameOver && HudManager.Instance != null && !HudManager.Instance.IsIntroDisplayed
        && !HudManager.Instance.Chat.IsOpenOrOpening && MeetingHud.Instance == null && ExileController.Instance == null
        && !SHRRoleAssignment.Capturing && !SHRRoleAssignment.Initializing && !SHRAntiBlackout.Active
        && (ModeManager.IsMode(ModeId.Default) || ModeManager.IsMode(ModeId.SuperHostRoles));

    internal static void Update()
    {
        bool toggle = Input.GetKeyDown(KeyCode.Delete);
        if (menu != null && (!CanOpen || toggle || Input.GetKeyDown(KeyCode.Escape)))
        {
            GameObject.Destroy(menu);
            menu = null;
            return;
        }
        if (menu != null || !toggle || !CanOpen) return;

        var source = AssetManager.GetAsset<GameObject>("BugReport_Top");
        buttonTemplate = source?.transform.Find("Buttons/Button_Bug")?.gameObject;
        var frame = AssetManager.GetAsset<GameObject>("BugReportUI_bg");
        if (buttonTemplate == null || frame == null) return;
        menu = GameObject.Instantiate(frame, HudManager.Instance.transform);
        menu.transform.localPosition = new Vector3(0f, 0f, -100f);
        menu.transform.localScale = Vector3.one * 0.5f;
        menu.transform.Find("ReturnButton")?.gameObject.SetActive(false);
        Attach(menu.transform.Find("closeButton").gameObject, () => GameObject.Destroy(menu));
        playerId = PlayerControl.LocalPlayer?.PlayerId;
        page = 0;
        selectedTeam = AssignedTeamType.Crewmate;
        Render();
    }

    private static ExPlayerControl[] Players() => ExPlayerControl.ExPlayerControls
        .Where(player => player?.Data != null && !player.Data.Disconnected && player.IsAlive()
            && !player.Player.notRealPlayer && !player.Player.IsWaitingSpawn())
        .OrderBy(player => player.PlayerId).ToArray();

    private static bool CanAssign(IRoleBase role, ExPlayerControl player)
    {
        if (role.HiddenOption || role.AssignedTeams.Count == 0) return false;
        if (role.AvailableMaps.Length > 0
            && !role.AvailableMaps.Any(map => (int)map == GameOptionsManager.Instance.CurrentGameOptions.MapId)) return false;
        return !ModeManager.IsMode(ModeId.SuperHostRoles) || !SHRPlayerOptions.IsVanillaGuest(player.Player)
            || SHRRoleTypes.IsSupported(role.Role) && SHRRoleTypes.IsAvailableOnMap(role.Role, GameOptionsManager.Instance.CurrentGameOptions.MapId);
    }

    private static void Render()
    {
        if (content != null)
        {
            content.SetActive(false);
            GameObject.Destroy(content);
        }
        content = new GameObject("DebugRoleContent");
        content.transform.SetParent(menu.transform, false);
        var players = Players();
        if (players.Length == 0)
        {
            AddButton("割り当て対象がいません", 0f, 1f, null);
            return;
        }
        var target = players.FirstOrDefault(player => player.PlayerId == playerId) ?? players[0];
        playerId = target.PlayerId;
        AddButton($"対象: {SHRCamouflagerController.OriginalName(target.Player)} ▸", 0f, 3.0f, () =>
        {
            var current = Players();
            if (current.Length == 0) { Render(); return; }
            int index = Array.FindIndex(current, player => player.PlayerId == playerId);
            playerId = current[(index + 1) % current.Length].PlayerId;
            page = 0;
            Render();
        });
        for (int i = 0; i < Teams.Length; i++)
        {
            var team = Teams[i];
            Color teamColor = team switch
            {
                AssignedTeamType.Crewmate => Color.white,
                AssignedTeamType.Impostor => Palette.ImpostorRed,
                _ => new Color32(190, 190, 190, 255)
            };
            string label = ModHelpers.Cs(teamColor, ModTranslation.GetString(team.ToString()));
            AddButton(label, (i - 1) * 3.8f, 2.15f, () =>
            {
                selectedTeam = team;
                page = 0;
                Render();
            }, selected: team == selectedTeam);
        }
        var roles = CustomRoleManager.AllRoles
            .Where(role => role.AssignedTeam == selectedTeam && CanAssign(role, target))
            .OrderBy(role => ModTranslation.GetString(role.RoleName)).ToArray();
        int maxPage = Math.Max(0, (roles.Length - 1) / PageSize);
        page = Math.Clamp(page, 0, maxPage);
        int index = 0;
        foreach (var role in roles.Skip(page * PageSize).Take(PageSize))
        {
            string label = ModHelpers.Cs(role.RoleColor, ModTranslation.GetString(role.RoleName));
            AddButton(label, (index % Columns - 2) * 2.68f, 1.25f - (index / Columns) * 0.65f, () =>
            {
                if (!CanOpen) return;
                var current = Players().FirstOrDefault(player => player.PlayerId == playerId);
                if (current == null || !CanAssign(role, current)) { Render(); return; }
                current.RpcCustomSetRoleInGame(role.Role);
                GameObject.Destroy(menu);
                menu = null;
            });
            index++;
        }
        if (roles.Length == 0) AddButton("選べる役職がありません", 0f, 0.3f, null);
        AddButton("＜", -2.2f, -2.95f, page == 0 ? null : () => { page--; Render(); });
        AddButton($"{page + 1} / {maxPage + 1}", 0f, -2.95f, null);
        AddButton("＞", 2.2f, -2.95f, page == maxPage ? null : () => { page++; Render(); });
    }

    private static void AddButton(string label, float x, float y, Action onClick, bool selected = false)
    {
        var button = GameObject.Instantiate(buttonTemplate, content.transform);
        button.transform.localPosition = new Vector3(x, y, -10f);
        button.transform.localScale = Vector3.one * 0.43f;
        var text = button.transform.Find("Text").GetComponent<TextMeshPro>();
        text.text = label;
        text.enableAutoSizing = true;
        text.enableWordWrapping = false;
        Attach(button, onClick);
        var highlight = button.transform.Find("Selected");
        if (highlight != null)
        {
            highlight.gameObject.SetActive(selected);
            if (onClick != null && !selected)
            {
                var passive = button.GetComponent<PassiveButton>();
                passive.OnMouseOver.AddListener((UnityAction)(() => highlight.gameObject.SetActive(true)));
                passive.OnMouseOut.AddListener((UnityAction)(() => highlight.gameObject.SetActive(false)));
            }
        }
        button.SetActive(true);
    }

    private static void Attach(GameObject button, Action onClick)
    {
        var passive = button.GetComponent<PassiveButton>() ?? button.AddComponent<PassiveButton>();
        passive.Colliders = new Collider2D[] { button.GetComponent<Collider2D>() };
        passive.OnClick = new();
        passive.OnMouseOver = new();
        passive.OnMouseOut = new();
        passive.enabled = onClick != null;
        if (onClick != null) passive.OnClick.AddListener((UnityAction)(() => onClick()));
    }
}
#endif
