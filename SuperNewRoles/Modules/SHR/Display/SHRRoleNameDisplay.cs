using System.Collections.Generic;
using System.Linq;
using System;
using System.Text.RegularExpressions;
using HarmonyLib;
using InnerNet;
using SuperNewRoles.Modules;
using SuperNewRoles.Patches;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.Modifiers;
using UnityEngine;

namespace SuperNewRoles.Mode;

public static class SHRRoleNameDisplay
{
    private sealed record SentName(PlayerControl Player, string Original, string Display);
    private static readonly Dictionary<byte, SentName> Sent = new();
    private static readonly List<byte> Remove = new();
    private static float nextUpdate;
    private static bool meetingPending;
    internal static bool IsInMeeting => meetingPending || MeetingHud.Instance != null;

    internal static string GetSelfDisplayName(PlayerControl player)
        => Sent.TryGetValue(player.PlayerId, out var entry) && entry.Player == player
            ? entry.Display : player.Data.PlayerName;

    internal static string FormatName(string role, string name, bool inMeeting)
        => string.IsNullOrEmpty(name) ? $"<size=75%>{role}</size>" : inMeeting
            ? $"{name}\n<size=75%>{role}</size>"
            : $"<size=75%>{role}</size>\n{name}";

    internal static void Refresh() => nextUpdate = 0f;

    internal static string FormatGhostChatName(string name, bool ghost, bool meeting)
    {
        if (!ghost || meeting || string.IsNullOrEmpty(name)) return name;
        string singleLine = Regex.Replace(name, @"\r\n?|\n|<br\s*/?>", " ", RegexOptions.IgnoreCase);
        return "<nobr>" + singleLine.Replace("<nobr>", "", StringComparison.OrdinalIgnoreCase)
            .Replace("</nobr>", "", StringComparison.OrdinalIgnoreCase) + "</nobr>";
    }

    internal static string FormatForViewer(PlayerControl viewer, string name)
        => FormatGhostChatName(name, ModeManager.IsMode(ModeId.SuperHostRoles)
            && IsUnmodded(viewer) && viewer.Data.IsDead, IsInMeeting);

    private static bool IsUnmodded(PlayerControl player)
        => SHRPlayerOptions.IsVanillaGuest(player);

    public static void Restore()
    {
        SHRDatahackerInformation.Clear();
        SHRMadKillerSupport.Restore();
        var client = AmongUsClient.Instance;
        if (client != null && client.AmHost)
        {
            foreach (var entry in Sent.Values)
            {
                var player = entry.Player;
                if (player == null || player.Data == null || player.Data.Disconnected || player.AmOwner) continue;
                if (client.GetClientIdFromCharacter(player) < 0) continue;
                player.RpcSetNamePrivate(player.Data.PlayerName ?? entry.Original, player);
            }
        }
        Sent.Clear();
        SHRMeetingNameBrightness.Restore();
        nextUpdate = 0f;
    }

    private static void Update()
    {
        var client = AmongUsClient.Instance;
        if (client == null || !client.AmHost)
        {
            Sent.Clear();
            return;
        }
        if (!ModeManager.IsMode(ModeId.SuperHostRoles)
            || client.GameState != InnerNetClient.GameStates.Started)
        {
            if (Sent.Count > 0) Restore();
            return;
        }
        if (SHRVictoryDisplay.Active || SHRAntiBlackout.Active || Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + 0.5f;
        bool hideAndSeek = SuperNewRoles.Patches.HideAndSeekNames.Active;
        if (!hideAndSeek) SHRMadKillerSupport.Update();

        Remove.Clear();
        foreach (var pair in Sent)
            if (pair.Value.Player == null || pair.Value.Player.Data == null || pair.Value.Player.Data.Disconnected)
                Remove.Add(pair.Key);
        foreach (byte id in Remove) Sent.Remove(id);

        foreach (var player in PlayerControl.AllPlayerControls)
        {
            if (player == null || player.AmOwner || player.Data == null || player.Data.Disconnected
                || player.Data.Role == null || client.GetClientIdFromCharacter(player) < 0) continue;
            ExPlayerControl exPlayer = player;
            if (exPlayer == null) continue;
            if (SHRWaveCannonController.IsDisplaying(player.PlayerId) && MeetingHud.Instance == null) continue;
            string roleInfo = NameText.GetRoleInfoText(exPlayer);
            roleInfo = SHRCatSupport.RoleText(exPlayer) ?? roleInfo;
            foreach (var hide in exPlayer.GetAbilities<HideMyRoleWhenAliveAbility>())
                hide.DisplayFalseRoleNameWhileAlive(exPlayer, ref roleInfo);
            if (exPlayer.ModifierRole.HasFlag(Roles.ModifierRoleId.ModifierGuesser)
                && !exPlayer.GetAbilities<HideMyRoleWhenAliveAbility>().Any(hide =>
                    hide.IsModifierHiddenWhileAlive(exPlayer, Roles.ModifierRoleId.ModifierGuesser)))
                roleInfo = Roles.Modifiers.ModifierGuesser.Instance.ModifierMark(exPlayer).Replace("{0}", roleInfo + " ");
            if (exPlayer.ModifierRole.HasFlag(Roles.ModifierRoleId.ModifierSpelunker)
                && !exPlayer.GetAbilities<HideMyRoleWhenAliveAbility>().Any(hide =>
                    hide.IsModifierHiddenWhileAlive(exPlayer, Roles.ModifierRoleId.ModifierSpelunker)))
                roleInfo = ModifierSpelunker.Instance.ModifierMark(exPlayer).Replace("{0}", roleInfo + " ");
            string original = SHRCamouflagerController.OriginalName(player);
            bool masked = SHRCamouflagerController.IsMasked(player) && !meetingPending && MeetingHud.Instance == null;
            string selfName = masked ? "" : original;
            if (!masked && IsUnmodded(player)) selfName += Quarreled.MarkFor(exPlayer, exPlayer);
            if (!masked && IsUnmodded(player) && exPlayer.GetAbility<LoversAbility>() is { couple: not null } lovers)
                selfName += ModHelpers.Cs(exPlayer.IsDead() ? lovers.HeartColor : Lovers.Instance.RoleColor, "♥");
            string display = IsUnmodded(player)
                ? FormatName(roleInfo + SHRAbilityCountDisplay.GetText(exPlayer) + (masked ? "" : (exPlayer.GetAbility<SHRBatchRoleAbility>()?.Status ?? "")
                    + (exPlayer.GetAbility<SHRCrewRoleAbility>()?.Status ?? ""))
                    + (masked ? "" : exPlayer.GetAbility<SHRCrewActionAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRConjurerAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHREvilSeerAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRBansheeAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRRocketAbility>()?.Status ?? "")
                    + NameText.GetTaskProgressText(exPlayer)
                    + (masked ? "" : exPlayer.GetAbility<SHREvilHackerAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRNeutralActionAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRNeutralRoleAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRBlackHatHackerAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRSafecrackerAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRShamanAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRVentTrapperAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRWellBehaverAbility>()?.Status ?? "")
                    + (masked ? "" : exPlayer.GetAbility<SHRPsychometristAbility>()?.Status ?? "")
                    + (!masked && SHRVentTrapEffects.IsStunned(player) ? " [" + ModTranslation.GetString("VentTrapperStunMessage") + "]" : "")
                    + SHRCatSupport.SuicideWarning(exPlayer)
                    + (masked ? "" : SHRDatahackerInformation.SelfArrows(exPlayer)), selfName, IsInMeeting)
                : original;
            if (!string.IsNullOrEmpty(SHRRocketNotice.Text)) display += "\n" + SHRRocketNotice.Text;
            string nunNotice = IsUnmodded(player) ? SHRNunNotice.Text(player) : "";
            if (!string.IsNullOrEmpty(nunNotice)) display += "\n" + nunNotice;
            display += SHRVultureReportNotice.Text(player.PlayerId);
            if (IsUnmodded(player) && !string.IsNullOrEmpty(SHRTeleporterNotice.Text))
                display += "\n" + SHRTeleporterNotice.Text;
            if (IsUnmodded(player) && !masked && !IsInMeeting && ExileController.Instance == null
                && SHRClergyVision.ShowsNotice(exPlayer))
                display += "\n" + ModTranslation.GetString("ClergyEffectMessage");
            if (IsUnmodded(player) && !IsInMeeting && ExileController.Instance == null)
            {
                string waveNotice = SHRWaveCannonController.Notice;
                if (!string.IsNullOrEmpty(waveNotice)) display += "\n" + waveNotice;
                if (SHRJumpDancerAbility.IsJumping(player))
                    display += "\n" + ModTranslation.GetString("SHR.JumpDancer.Dancing");
            }
            display = hideAndSeek && IsUnmodded(player)
                ? roleInfo + SHRHideAndSeekCooldownDisplay.GetText(exPlayer)
                : FormatForViewer(player, display);
            if (Sent.TryGetValue(player.PlayerId, out var previous)
                && previous.Player == player && previous.Display == display) continue;
            if (display == original && !Sent.ContainsKey(player.PlayerId)) continue;
            player.RpcSetNamePrivate(display, player);
            Sent[player.PlayerId] = new SentName(player, original, display);
        }
        SHRDatahackerInformation.Update();
        SHRMeetingNameBrightness.Update();
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    public static class HudUpdatePatch
    {
        public static void Postfix() => Update();
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.StartMeeting))]
    public static class MeetingPatch
    {
        public static void Prefix()
        {
            meetingPending = true;
            nextUpdate = 0f;
            Update();
        }
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Close))]
    public static class MeetingClosePatch
    {
        public static void Postfix()
        {
            meetingPending = false;
            nextUpdate = 0f;
            SHRMeetingNameBrightness.Update();
        }
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
    public static class GameEndPatch
    {
        public static void Prefix()
        {
            if (!SHRVictoryDisplay.Active) Restore();
            else Sent.Clear();
        }
    }

    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.Start))]
    public static class LobbyPatch
    {
        public static void Prefix()
        {
            SHRVictoryDisplay.RestoreLobbyNames();
            Restore();
            meetingPending = false;
        }
    }

    [HarmonyPatch(typeof(InnerNetClient), nameof(InnerNetClient.HandleDisconnect))]
    public static class DisconnectPatch
    {
        public static void Postfix()
        {
            SHRDatahackerInformation.Clear();
            SHRMeetingNameBrightness.Clear();
            Sent.Clear();
            nextUpdate = 0f;
            meetingPending = false;
        }
    }
}
