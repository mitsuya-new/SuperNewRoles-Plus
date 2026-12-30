using System;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using AmongUs.InnerNet.GameDataMessages;
using Hazel;
using InnerNet;
using SuperNewRoles.Modules;
using SuperNewRoles.Modules.Compatibility;
using SuperNewRoles.Patches;
using UnityEngine;

namespace SuperNewRoles.Mode;

internal static class SHRVictoryDisplay
{
    private static int? presentationGameId;

    internal static bool Active => AmongUsClient.Instance != null && presentationGameId == AmongUsClient.Instance.GameId;

    internal static RoleTypes PresentationRole(bool winner, bool dead, bool crewVictory = false)
        => (winner != crewVictory, dead) switch
        {
            (true, false) => RoleTypes.Impostor,
            (true, true) => RoleTypes.ImpostorGhost,
            (false, false) => RoleTypes.Crewmate,
            _ => RoleTypes.CrewmateGhost,
        };

    internal static GameOverReason PresentationReason(GameOverReason reason)
        => reason is GameOverReason.ImpostorsByVote or GameOverReason.ImpostorsBySabotage
            or GameOverReason.CrewmatesByVote or GameOverReason.CrewmatesByTask
            ? reason : GameOverReason.ImpostorsByKill;

    internal static string HiddenName(byte playerId) => $"<size=0>{playerId}</size>";

    internal static string FormatSubtitle(string title, string color)
        => $"<voffset=12em><color=#{color}>{title}</color></voffset>";

    internal static string VictoryName(GameOverReason reason, string translatedTitle)
    {
        string label = reason switch
        {
            (GameOverReason)CustomGameOverReason.JackalWin => ModTranslation.GetString("SHRJackalVictoryTeam"),
            (GameOverReason)CustomGameOverReason.TaskerWin => ModTranslation.GetString("ImpostorWin"),
            _ => translatedTitle.Replace('\n', ' '),
        };
        return ModTranslation.GetString("SHRVictoryName", label);
    }

    internal static GameOverReason Prepare(EndGameCondition condition)
    {
        GameOverReason fallback = EndGameManagerSetUpPatch.NetworkEndReason(condition.reason, true);
        if (condition.IsHaison || condition.winners.Count == 0 || ModHelpers.IsHnS()) return fallback;
        var client = AmongUsClient.Instance;
        var players = PlayerControl.AllPlayerControls.ToArray().Where(p => p?.Data != null && !p.Data.Disconnected).ToArray();
        var winners = condition.winners.ToHashSet();
        var carrier = players.Where(p => winners.Contains(p.PlayerId))
            .OrderBy(p => p.Data.IsDead).ThenBy(p => p.PlayerId).FirstOrDefault();
        if (carrier == null) return fallback;
        var viewers = players.Where(IsVanillaViewer)
            .Select(viewer => (PlayerId: viewer.PlayerId, ClientId: client.GetClientIdFromCharacter(viewer)))
            .Where(viewer => viewer.ClientId >= 0).ToArray();
        if (viewers.Length == 0) return fallback;

        // Restore temporary gameplay names before sending the final presentation names.
        SHRCamouflagerController.StopAll();
        SHRBakeryExile.Restore();
        string title = FormatSubtitle(VictoryName(condition.reason, condition.UpperText),
            ColorUtility.ToHtmlStringRGB(condition.UpperTextColor));
        bool crewVictory = condition.reason is GameOverReason.CrewmatesByVote or GameOverReason.CrewmatesByTask;
        bool sent = false;
        foreach (var viewer in viewers)
        {
            try
            {
                var recipient = players.First(p => p.PlayerId == viewer.PlayerId);
                byte carrierId = winners.Contains(viewer.PlayerId) ? viewer.PlayerId : carrier.PlayerId;
                WriteTable(client, viewer.ClientId, players, recipient, winners, carrierId, title, crewVictory);
                sent = true;
            }
            catch (Exception ex)
            {
                Logger.Warning($"Could not send the SHR victory display to player {viewer.PlayerId}: {ex.Message}");
            }
        }
        if (!sent) return fallback;
        presentationGameId = client.GameId;
        return PresentationReason(condition.reason);
    }

    internal static void RestoreLobbyNames()
    {
        bool restore = Active;
        presentationGameId = null;
        var client = AmongUsClient.Instance;
        if (!restore || client?.AmHost != true) return;
        var players = PlayerControl.AllPlayerControls.ToArray().Where(p => p?.Data != null && !p.Data.Disconnected).ToArray();
        foreach (var viewer in players.Where(IsVanillaViewer))
        {
            int viewerId = client.GetClientIdFromCharacter(viewer);
            if (viewerId >= 0)
                WriteTable(client, viewerId, players);
        }
    }

    private static bool IsVanillaViewer(PlayerControl viewer)
        => SHRPlayerOptions.IsVanillaGuest(viewer) && !SNRProtocolCompatibility.IsOfficialPeer(viewer.PlayerId);

    private static void WriteTable(AmongUsClient client, int viewerId, PlayerControl[] players,
        PlayerControl viewer = null, HashSet<byte> winners = null, byte carrier = byte.MaxValue,
        string title = null, bool crewVictory = false)
    {
        MessageWriter writer = MessageWriter.Get(SendOption.Reliable);
        try
        {
            StartPacket();
            foreach (var subject in players)
            {
                if (writer.Length > 550)
                {
                    SendPacket();
                    writer.Clear(SendOption.Reliable);
                    StartPacket();
                }
                if (winners != null)
                {
                    RoleTypes role = PresentationRole(winners.Contains(subject.PlayerId), subject.Data.IsDead, crewVictory);
                    SHRMeetingChat.WriteState(writer, viewer, subject, hide: false,
                        overrideRole: role, overrideDead: subject.Data.IsDead);
                    writer.StartMessage((byte)GameDataTypes.RpcFlag);
                    writer.WritePacked(subject.NetId);
                    writer.Write((byte)RpcCalls.SetRole);
                    new RpcSetRoleMessage(subject.NetId, role, true).SerializeRpcValues(writer);
                    writer.EndMessage();
                }
                string name = winners == null ? subject.Data.PlayerName : subject.PlayerId == carrier ? title : HiddenName(subject.PlayerId);
                SHRMeetingChat.WriteName(writer, subject, name ?? "");
            }
            SendPacket();
        }
        finally
        {
            writer.Recycle();
        }

        void StartPacket()
        {
            writer.StartMessage(Tags.GameDataTo);
            writer.Write(client.GameId);
            writer.WritePacked(viewerId);
        }

        void SendPacket()
        {
            writer.EndMessage();
            client.SendOrDisconnect(writer);
        }
    }
}
