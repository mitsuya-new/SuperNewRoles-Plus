using InnerNet;

namespace SuperNewRoles.Mode;

public static class SHRGameLifecycle
{
    private static bool introFinished;

    internal static void ResetIntro() => introFinished = false;
    internal static void OnIntroFinished() => introFinished = true;

    internal static bool CanTickPlayerTimer(PlayerControl player)
        => introFinished && IsReady && HudManager.Instance.IsIntroDisplayed == false
            && MeetingHud.Instance == null && ExileController.Instance == null && !SHRAntiBlackout.Active
            && player != null && !SHRRoleAssignment.IsInitializing(player) && !player.IsWaitingSpawn();

    public static bool IsReady => AmongUsClient.Instance != null
        && AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started
        && !AmongUsClient.Instance.IsGameOver && !SHRRoleAssignment.Capturing
        && ShipStatus.Instance != null && HudManager.Instance != null;
}
