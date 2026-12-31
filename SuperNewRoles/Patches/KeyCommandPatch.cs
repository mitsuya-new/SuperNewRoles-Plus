using System;
using System.Linq;
using HarmonyLib;
using SuperNewRoles.HelpMenus;
using SuperNewRoles.GameSettings;
using SuperNewRoles.Modules;
using SuperNewRoles.Mode;
using UnityEngine;

namespace SuperNewRoles.Patches;


[HarmonyPatch(typeof(ControllerManager), nameof(ControllerManager.Update))]
class ControllerManagerUpdatePatch
{
    static readonly (int, int)[] resolutions = { (480, 270), (640, 360), (800, 450), (1280, 720), (1600, 900), (1920, 1080) };
    static int resolutionIndex = 0;
    static AudioSource source;

    public static KeyCode[] HaisonKeyCodes = [KeyCode.H, KeyCode.LeftShift, KeyCode.RightShift];
    static KeyCode[] ForceEndMeetingKeyCodes = [KeyCode.M, KeyCode.LeftShift, KeyCode.RightShift];
    static readonly KeyCode[] ForceStartMeetingKeyCodes = [KeyCode.N, KeyCode.LeftShift, KeyCode.RightShift];
    static readonly KeyCode[] KillFlashKeyCodes = [KeyCode.K, KeyCode.L, KeyCode.LeftControl];
    static KeyCode[] LogKeyCodes = [KeyCode.S, KeyCode.LeftShift, KeyCode.RightShift];


    public static void Postfix()
    {
#if DEBUG
        DebugRoleMenu.Update();
#endif
        //解像度変更
        if (Input.GetKeyDown(KeyCode.F9))
        {
            resolutionIndex++;
            if (resolutionIndex >= resolutions.Length) resolutionIndex = 0;
            ResolutionManager.SetResolution(resolutions[resolutionIndex].Item1, resolutions[resolutionIndex].Item2, false);
        }

        // その時点までのlogを切り出す
        if (ModHelpers.GetManyKeyDown(LogKeyCodes))
        {
            // TODO: 後で実装
            string via = "KeyCmdVia";
            throw new NotImplementedException("LogKey not supported");
            // LoggerPlus.SaveLog(via, via);
        }
        if (!AmongUsClient.Instance.AmHost) return;
        //　ゲーム中
        if (AmongUsClient.Instance.GameState == AmongUsClient.GameStates.Started)
        {
            if (ModHelpers.GetManyKeyDown(KillFlashKeyCodes))
                SHRKillFlash.Request(PlayerControl.LocalPlayer);
            if (!AmongUsClient.Instance.IsGameOver && MeetingHud.Instance == null && ExileController.Instance == null
                && ShipStatus.Instance != null && MeetingRoomManager.Instance != null && HudManager.Instance != null
                && ModHelpers.GetManyKeyDown(ForceStartMeetingKeyCodes)
                && !HudManager.Instance.IsIntroDisplayed
                && !SHRRoleAssignment.Capturing && !SHRRoleAssignment.Initializing
                && !SHRAntiBlackout.Active && !SHRBalancerMeeting.Active
                && !(GameOptionsManager.Instance.CurrentGameOptions.MapId == 4
                    && PlayerControl.AllPlayerControls.ToArray().Any(player => player?.Data != null && !player.Data.Disconnected
                        && !player.notRealPlayer && player.IsWaitingSpawn()))
                && PlayerControl.LocalPlayer?.Data != null && !PlayerControl.LocalPlayer.Data.Disconnected)
            {
                var reporter = PlayerControl.LocalPlayer;
                Logger.Info($"Opening shortcut meeting reporter={reporter.PlayerId} intro={HudManager.Instance.IsIntroDisplayed} initializing={SHRRoleAssignment.Initializing}", "Meeting.Shortcut");
                int remaining = reporter.RemainingEmergencies;
                try
                {
                    EmergencyMeetingLimit.WithoutConsumingMeeting(() =>
                    {
                        MeetingRoomManager.Instance.AssignSelf(reporter, null);
                        HudManager.Instance.OpenMeetingRoom(reporter);
                        reporter.RpcStartMeeting(null);
                    });
                }
                finally
                {
                    reporter.RemainingEmergencies = remaining;
                }
            }
            // 廃村
            if (ModHelpers.GetManyKeyDown(HaisonKeyCodes))
            {
                Logger.Info("===================== 廃村 ======================", "End Game");
                EndGamer.RpcHaison();
                ShipStatus.Instance.enabled = false;
            }
            // 会議を強制終了
            if (MeetingHud.Instance != null && ModHelpers.GetManyKeyDown(ForceEndMeetingKeyCodes))
            {
                MeetingHud.Instance.RpcClose();
            }
        }
        else if (AmongUsClient.Instance.GameState == AmongUsClient.GameStates.Joined && GameStartManager.Instance != null)
        {
            if (Input.GetKeyDown(KeyCode.F7))
            {
                FastDestroyableSingleton<GameStartManager>.Instance.ResetStartState();
            }
            else if (Input.GetKeyDown(KeyCode.F8))
            {
                FastDestroyableSingleton<GameStartManager>.Instance.countDownTimer = 0;
            }
        }
    }
}


[HarmonyPatch(typeof(KeyboardJoystick), nameof(KeyboardJoystick.Update))]
class Pastepatch
{
    static readonly KeyCode[] PasteKeyCodes = [KeyCode.LeftControl, KeyCode.V];
    static readonly KeyCode[] CutKeyCodes = [KeyCode.LeftControl, KeyCode.X];
    static readonly KeyCode[] CopyKeyCodes = [KeyCode.LeftControl, KeyCode.C];

    static void Postfix()
    {
        if (FastDestroyableSingleton<HudManager>.Instance.Chat.IsOpenOrOpening)
        {
            if (ModHelpers.GetManyKeyDown(PasteKeyCodes))
            {
                FastDestroyableSingleton<HudManager>.Instance.Chat.freeChatField.textArea.SetText(FastDestroyableSingleton<HudManager>.Instance.Chat.freeChatField.textArea.text + GUIUtility.systemCopyBuffer);
            }
            if (ModHelpers.GetManyKeyDown(CutKeyCodes))
            {
                GUIUtility.systemCopyBuffer = FastDestroyableSingleton<HudManager>.Instance.Chat.freeChatField.textArea.text;
                FastDestroyableSingleton<HudManager>.Instance.Chat.freeChatField.textArea.Clear();
            }
            if (ModHelpers.GetManyKeyDown(CopyKeyCodes))
            {
                GUIUtility.systemCopyBuffer = FastDestroyableSingleton<HudManager>.Instance.Chat.freeChatField.textArea.text;
            }
        }
    }
}
