using System;
using System.Linq;
using AmongUs.GameOptions;
using HarmonyLib;
using InnerNet;
using SuperNewRoles.Events;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;
using UnityEngine;

namespace SuperNewRoles.Mode;

internal static class AssassinMeeting
{
    private static ExPlayerControl assassin;
    private static int gameId;
    private static float deadline;
    private static float voteDeadline;
    private static MeetingHud guessMeeting;
    private static bool opening;
    private static bool resolved;

    private static bool Host => AmongUsClient.Instance?.AmHost == true
        && AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started
        && !AmongUsClient.Instance.IsGameOver;

    internal static bool Active => assassin != null && Host && AmongUsClient.Instance.GameId == gameId;
    internal static bool IsGuessMeeting(MeetingHud meeting) => Active && guessMeeting != null && guessMeeting == meeting;

    internal static void Clear()
    {
        assassin = null;
        guessMeeting = null;
        opening = resolved = false;
        voteDeadline = 0f;
    }

    private static bool Eligible(ExPlayerControl player) => !ModHelpers.IsHnS() && player?.Role == RoleId.Assassin
        && player.Data != null && !player.Data.Disconnected && player.IsAlive();

    internal static bool InterceptKill(ExPlayerControl player)
    {
        if (!Eligible(player) || AmongUsClient.Instance == null) return false;
        if (!AmongUsClient.Instance.AmHost) return ModeManager.IsMode(ModeId.Default);
        return Queue(player);
    }

    private static bool Queue(ExPlayerControl player)
    {
        if (!Host) return false;
        if (Active) return assassin == player && !resolved;

        Clear();
        assassin = player;
        gameId = AmongUsClient.Instance.GameId;
        deadline = Time.unscaledTime + 45f;
        return true;
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.RpcVotingComplete))]
    private static class ExilePatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(MeetingHud __instance, ref NetworkedPlayerInfo exiled, ref bool tie)
        {
            if (!Host || IsGuessMeeting(__instance) || exiled == null) return;
            ExPlayerControl player = exiled;
            if (!Eligible(player) || !Queue(player)) return;
            exiled = null;
            tie = true;
        }
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start))]
    private static class MeetingStartPatch
    {
        private static void Postfix(MeetingHud __instance)
        {
            if (!Active || !opening) return;
            opening = false;
            guessMeeting = __instance;
            foreach (var player in PlayerControl.AllPlayerControls)
                if (player?.Data != null && !player.Data.Disconnected && !player.notRealPlayer)
                    SHRChatCommands.Reply(player, ModTranslation.GetString("Assassin"), ModTranslation.GetString(
                        player.PlayerId == assassin.PlayerId ? "Assassin.Vote" : "Assassin.Meeting"));
        }
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.CastVote))]
    private static class VotePatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(MeetingHud __instance, [HarmonyArgument(0)] PlayerId source, [HarmonyArgument(1)] PlayerId target)
        {
            if (!IsGuessMeeting(__instance)) return true;
            if (resolved) return false;
            if (source != assassin.PlayerId)
            {
                __instance.RpcClearVote(source);
                return false;
            }
            if (__instance.state is not (MeetingHud.MeetingStates.NotVoted or MeetingHud.MeetingStates.Voted))
                return false;

            var selected = ExPlayerControl.ById(target);
            if (selected == assassin || selected?.Data == null || selected.Data.Disconnected ||
                selected.Player.notRealPlayer || !selected.IsAlive())
            {
                __instance.RpcClearVote(source);
                return false;
            }

            Resolve(selected.Role == RoleId.Marlin);
            return false;
        }
    }

    private static void Resolve(bool foundMarlin)
    {
        if (resolved || guessMeeting == null) return;
        resolved = true;
        if (foundMarlin && !(CustomOptionManager.DebugMode && CustomOptionManager.DebugModeNoGameEnd))
        {
            if (ShipStatus.Instance != null) ShipStatus.Instance.enabled = false;
            var winners = ExPlayerControl.ExPlayerControls.Where(player => player.IsImpostorWinTeam()).ToHashSet();
            EndGamer.EndGame(GameOverReason.ImpostorsByVote, WinType.SpecialImpostor, winners, Palette.ImpostorRed, "ImpostorWin");
            return;
        }

        var votes = guessMeeting.playerStates.Select(area => new MeetingHud.VoterState
        {
            VoterId = area.PlayerId,
            VotedForId = byte.MaxValue
        }).ToArray();
        var exiled = !foundMarlin && assassin.IsAlive() && !assassin.Data.Disconnected ? assassin.Data : null;
        guessMeeting.RpcVotingComplete(votes, exiled, exiled == null, false, 0);
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    private static class UpdatePatch
    {
        private static void Postfix(HudManager __instance)
        {
            if (!Active) return;
            if (resolved)
            {
                if (guessMeeting == null) Clear();
                return;
            }
            if (guessMeeting != null)
            {
                if (!Eligible(assassin))
                {
                    Resolve(false);
                    return;
                }

                if (guessMeeting.state is not (MeetingHud.MeetingStates.NotVoted or MeetingHud.MeetingStates.Voted))
                    return;
                if (voteDeadline == 0f)
                {
                    int time = GameOptionsManager.Instance.CurrentGameOptions.GetInt(Int32OptionNames.VotingTime);
                    voteDeadline = Time.unscaledTime + (time > 0 ? time : 60f);
                }
                if (Time.unscaledTime >= voteDeadline) Resolve(false);
                return;
            }

            if (Time.unscaledTime >= deadline || !Eligible(assassin))
            {
                var player = assassin;
                Clear();
                if (Eligible(player)) player.RpcCustomDeath(CustomDeathType.Exile);
                return;
            }

            if (opening || MeetingHud.Instance != null || ExileController.Instance != null ||
                Minigame.Instance?.TryCast<SpawnInMinigame>() != null || SHRAntiBlackout.Active ||
                !CheckGameEndPatch.CouldCheckEndGame || __instance.IsIntroDisplayed)
                return;

            var reporter = PlayerControl.LocalPlayer;
            if (reporter == null || MeetingRoomManager.Instance == null) return;
            opening = true;
            MeetingRoomManager.Instance.AssignSelf(reporter, null);
            __instance.OpenMeetingRoom(reporter);
            reporter.RpcStartMeeting(null);
        }
    }
}
