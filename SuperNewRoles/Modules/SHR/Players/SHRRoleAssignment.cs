using System;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using AmongUs.InnerNet.GameDataMessages;
using HarmonyLib;
using Hazel;
using InnerNet;
using SuperNewRoles.Modules;
using SuperNewRoles.Modules.Compatibility;
using SuperNewRoles.Patches;
using SuperNewRoles.Roles;

namespace SuperNewRoles.Mode;

public static class SHRRoleAssignment
{
    internal enum InitialRolePhase { ModdedPreparation, OfficialAssignment, NativeAssignment }

    internal static bool ShouldSendInitialTable(InitialRolePhase phase, bool nativeControls, bool officialPeer)
        => phase switch
        {
            InitialRolePhase.ModdedPreparation => !nativeControls && !officialPeer,
            InitialRolePhase.OfficialAssignment => !nativeControls && officialPeer,
            InitialRolePhase.NativeAssignment => nativeControls,
            _ => false
        };
    private static readonly Dictionary<byte, RoleTypes> VanillaRoles = new();
    private static readonly Dictionary<byte, (RoleTypes Role, float ResumeAt)> HideAndSeekHiders = new();
    private static readonly Dictionary<byte, RoleTypes> HideAndSeekSeekers = new();

    internal static bool IsHideAndSeekHider(PlayerControl player)
        => player != null && HideAndSeekHiders.ContainsKey(player.PlayerId);

    internal static bool IsHideAndSeekSeeker(PlayerControl player)
        => player != null && HideAndSeekSeekers.ContainsKey(player.PlayerId);

    internal static bool HoldingHideAndSeekControls(PlayerControl viewer)
        => viewer != null && HideAndSeekHiders.TryGetValue(viewer.PlayerId, out var start)
            && (UnityEngine.Time.unscaledTime < start.ResumeAt || HudManager.Instance?.IsIntroDisplayed == true);

    internal static RoleTypes ResolveHideAndSeekRoleView(PlayerControl subject, PlayerControl viewer, RoleTypes role)
    {
        if (subject != viewer)
        {
            if (subject?.Data is { IsDead: false } && HideAndSeekSeekers.TryGetValue(subject.PlayerId, out var seekerRole)
                && IsUnmodded(viewer))
                return seekerRole;
            return role;
        }
        if (!HoldingHideAndSeekControls(viewer) || RoleManager.Instance.GetRole(role)?.IsImpostor != true) return role;
        SHRRoleTypeUpdater.RequestUpdate((ExPlayerControl)subject);
        return HideAndSeekHiders[viewer.PlayerId].Role;
    }
    private static readonly Dictionary<byte, ExPlayerControl> PendingChanges = new();
    private static int assignmentGeneration;
    private sealed record IntroRequest(PlayerControl Viewer, PlayerControl[] Players, int ClientId, int Game, int Generation);
    private static readonly Dictionary<byte, IntroRequest> PendingIntros = new();
    private static readonly HashSet<byte> InitializingViewers = new();
    private static readonly Dictionary<(byte Viewer, byte Subject), RoleTypes> InitialRoleViews = new();
    internal static bool TrackInitialView(bool initializing, bool mixedIntro, bool introDisplayed)
        => initializing || (mixedIntro && introDisplayed);
    private static readonly HashSet<byte> MixedIntroViewers = new();
    private static bool TracksView(PlayerControl viewer)
        => viewer != null && TrackInitialView(IsInitializing(viewer), MixedIntroViewers.Contains(viewer.PlayerId),
            HudManager.Instance?.IsIntroDisplayed == true);
    internal static bool InitialRoleViewMatches(PlayerControl viewer, PlayerControl subject, RoleTypes role)
        => TracksView(viewer) && InitialRoleViews.TryGetValue((viewer.PlayerId, subject.PlayerId), out var sent) && sent == role;
    internal static void RecordInitialRoleView(PlayerControl viewer, PlayerControl subject, RoleTypes role)
    {
        if (TracksView(viewer)) InitialRoleViews[(viewer.PlayerId, subject.PlayerId)] = role;
    }
    internal static bool Initializing => InitializingViewers.Count != 0;
    internal static bool IsInitializing(PlayerControl viewer) => viewer != null && InitializingViewers.Contains(viewer.PlayerId);
    public static bool Capturing { get; private set; }
    internal static bool InitialOverride(bool unmoddedViewer) => unmoddedViewer;

    public static void Begin()
    {
        SHRSpawnPositionGuard.Clear();
        SHRRandomSpawn.Clear();
        SHRResetTransport.Clear();
        SHRRoleTypeUpdater.Clear();
        assignmentGeneration++;
        PendingIntros.Clear();
        MixedIntroViewers.Clear();
        InitializingViewers.Clear();
        InitialRoleViews.Clear();
        VanillaRoles.Clear();
        HideAndSeekHiders.Clear();
        HideAndSeekSeekers.Clear();
        PendingChanges.Clear();
        Capturing = AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;
    }

    public static void Abort()
    {
        assignmentGeneration++;
        PendingIntros.Clear();
        MixedIntroViewers.Clear();
        InitializingViewers.Clear();
        InitialRoleViews.Clear();
        Capturing = false;
        VanillaRoles.Clear();
        HideAndSeekHiders.Clear();
        HideAndSeekSeekers.Clear();
    }

    private static bool IsUnmodded(PlayerControl player)
        => SHRPlayerOptions.IsVanillaGuest(player);

    internal static RoleTypes GetViewRole(RoleId customRole, RoleTypes vanillaRole, bool isSelf,
        bool unmoddedSubject, RoleId viewerRole, bool unmoddedViewer, bool subjectIsImpostor)
    {
        if (!unmoddedViewer) return vanillaRole;
        if (isSelf && unmoddedSubject)
            return SHRRoleTypes.GetInitialRole(customRole) ?? vanillaRole;
        if ((viewerRole == RoleId.Jackal || SHRCrewRoleAbility.HasCrewImpostorControls(viewerRole) || SHRNeutralRoleAbility.UsesImpostorControls(viewerRole)
            || SHRHackerMadmateAbility.HasImpostorControls(viewerRole)) && subjectIsImpostor)
            return RoleTypes.Scientist;
        if (unmoddedSubject && (customRole == RoleId.Jackal || SHRCrewRoleAbility.HasCrewImpostorControls(customRole) || SHRNeutralRoleAbility.UsesImpostorControls(customRole)))
            return RoleTypes.Scientist;
        return vanillaRole;
    }

    public static void PrepareModdedClients()
    {
        foreach (var player in PlayerControl.AllPlayerControls)
            if (player?.Data?.Role != null) VanillaRoles.TryAdd(player.PlayerId, player.Data.Role.Role);
        if (ModHelpers.IsHnS())
        {
            foreach (var player in PlayerControl.AllPlayerControls)
            {
                if (player?.Data == null || player.Data.Disconnected ||
                    !VanillaRoles.TryGetValue(player.PlayerId, out var nativeRole)) continue;
                if (RoleManager.Instance.GetRole(nativeRole)?.IsImpostor == true)
                    HideAndSeekSeekers[player.PlayerId] = nativeRole;
                else if (IsUnmodded(player))
                    HideAndSeekHiders[player.PlayerId] = (nativeRole, float.PositiveInfinity);
            }
        }
        SendTables(InitialRolePhase.ModdedPreparation);
    }

    internal static void RefreshChangedRole(ExPlayerControl subject, bool refreshOptions = true)
    {
        if (Capturing || AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || subject?.Data == null || subject.IsDead() || subject.Data.Disconnected) return;
        if (SHRAntiBlackout.Active)
        {
            PendingChanges[subject.PlayerId] = subject;
            return;
        }
        bool impostor = subject.roleBase.AssignedTeam == AssignedTeamType.Impostor || SHRCatSupport.IsImpostorTeam(subject);
        RoleTypes canonical = impostor ? RoleTypes.Impostor : RoleTypes.Crewmate;
        VanillaRoles[subject.PlayerId] = canonical;
        bool changedView = false;
        foreach (var viewer in PlayerControl.AllPlayerControls.ToArray())
        {
            if (!SHRPlayerOptions.IsVanillaGuest(viewer)) continue;
            var role = GetViewRole(subject.Role, canonical, viewer == subject.Player, IsUnmodded(subject.Player),
                ((ExPlayerControl)viewer).Role, true, impostor);
            if (viewer == subject.Player || subject.Role == RoleId.SchrodingersCat || ((ExPlayerControl)viewer).Role == RoleId.SchrodingersCat)
                role = SHRMeetingChat.GetCurrentViewRole(viewer, subject.Player);
            changedView |= !InitialRoleViewMatches(viewer, subject.Player, role);
            SHRTestRoleAbility.SendRoleView(subject.Player, viewer, role);
        }
        if (SHRPlayerOptions.IsVanillaGuest(subject.Player))
            foreach (var other in PlayerControl.AllPlayerControls.ToArray())
            {
                if (other == subject.Player || other?.Data == null || other.Data.Disconnected) continue;
                ExPlayerControl ex = other;
                RoleTypes otherCanonical = VanillaRoles.TryGetValue(other.PlayerId, out var saved) ? saved
                    : ex.roleBase.AssignedTeam == AssignedTeamType.Impostor ? RoleTypes.Impostor : RoleTypes.Crewmate;
                var role = subject.Role is RoleId.SchrodingersCat or RoleId.Safecracker ? SHRMeetingChat.GetCurrentViewRole(subject.Player, other)
                    : GetViewRole(ex.Role, otherCanonical, false, IsUnmodded(other), subject.Role, true, ex.roleBase.AssignedTeam == AssignedTeamType.Impostor);
                changedView |= !InitialRoleViewMatches(subject.Player, other, role);
                SHRTestRoleAbility.SendRoleView(other, subject.Player, role);
            }
        if (!changedView && TracksView(subject.Player)) return;
        if (refreshOptions)
            SHRPlayerOptions.Send(subject.Player, killCooldown: SHRKillRequests.RemainingCooldown(subject.Player), resetKill: true, resetAbility: true);
        SHRRoleNameDisplay.Refresh();
    }

    internal static void FlushPendingChanges()
    {
        var changes = PendingChanges.Values.ToArray();
        PendingChanges.Clear();
        foreach (var subject in changes)
            if (ExPlayerControl.ById(subject.PlayerId) == subject) RefreshChangedRole(subject);
    }

    public static void Complete()
    {
        try
        {
            SendTables(InitialRolePhase.OfficialAssignment);
            SendTables(InitialRolePhase.NativeAssignment);
        }
        finally { Capturing = false; }
    }

    internal static bool UseSharedIntro(InitialRolePhase phase, IEnumerable<bool> nativeGuests)
        => phase == InitialRolePhase.NativeAssignment && nativeGuests.All(native => native);

    internal static bool StartIntroBeforeTasks(bool shared, bool ready, bool inScene, bool sameCharacter)
        => !shared && ready && inScene && sameCharacter;

    internal static bool CanKeepPendingIntro(InnerNetClient.GameStates state)
        => state is InnerNetClient.GameStates.Joined or InnerNetClient.GameStates.Started;

    internal static IEnumerable<byte> IntroPreparationSubjects(IEnumerable<byte> players, byte host)
        => players.Where(id => id != host);

    private static void PrepareIntro(AmongUsClient client, PlayerControl[] players, PlayerControl viewer, int recipient)
    {
        var host = players.FirstOrDefault(p => p.AmOwner);
        if (host == null) return;
        var byId = players.ToDictionary(p => p.PlayerId);
        using var batch = new SHRGameDataBatch(client, recipient);
        foreach (byte id in IntroPreparationSubjects(byId.Keys, host.PlayerId))
        {
            var subject = byId[id];
            batch.Add(writer => SHRMeetingChat.WriteInitialRoleState(writer, viewer ?? subject, subject, true));
        }
        Logger.Info($"Intro preparation recipient={recipient} players={players.Length} viewer={viewer?.PlayerId}", "SHR.Assign");
    }

    private static void SendTables(InitialRolePhase phase)
    {
        bool unmodded = phase == InitialRolePhase.NativeAssignment;
        var client = AmongUsClient.Instance;
        if (!Capturing || client == null || !client.AmHost) return;
        var players = PlayerControl.AllPlayerControls.ToArray()
            .Where(p => p != null && p.Data != null && !p.Data.Disconnected).ToArray();
        bool sharedPreparation = UseSharedIntro(phase, players.Where(p => !p.AmOwner).Select(IsUnmodded));
        if (sharedPreparation)
        {
            foreach (var player in players.Where(p => !p.AmOwner)) InitializingViewers.Add(player.PlayerId);
            PrepareIntro(client, players, null, -1);
        }
        foreach (var viewer in players)
        {
            if (viewer.AmOwner || !ShouldSendInitialTable(phase, IsUnmodded(viewer),
                SNRProtocolCompatibility.IsOfficialPeer(viewer.PlayerId))) continue;
            int viewerId = client.GetClientIdFromCharacter(viewer);
            if (viewerId < 0) continue;
            RoleId viewerRole = ((ExPlayerControl)viewer)?.Role ?? RoleId.None;
            Logger.Info($"Initial assignment viewer={viewer.PlayerId} name={viewer.Data.PlayerName} color={viewer.Data.DefaultOutfit.ColorId} platform={client.GetClientFromCharacter(viewer)?.PlatformData?.Platform} unmodded={unmodded} phase={phase}", "SHR.Assign");
            if (unmodded && !sharedPreparation)
            {
                InitializingViewers.Add(viewer.PlayerId);
                MixedIntroViewers.Add(viewer.PlayerId);
                PrepareIntro(client, players, viewer, viewerId);
            }
            MessageWriter writer = null;
            int count = 0;
            try
            {
                foreach (var subject in players)
                {
                    if (!VanillaRoles.TryGetValue(subject.PlayerId, out var vanilla))
                    {
                        if (subject.Data.Role == null) continue;
                        vanilla = subject.Data.Role.Role;
                    }
                    bool impostor = RoleManager.Instance.GetRole(vanilla)?.TeamType == RoleTeamTypes.Impostor;
                    var role = GetViewRole(((ExPlayerControl)subject)?.Role ?? RoleId.None, vanilla,
                        subject.PlayerId == viewer.PlayerId, IsUnmodded(subject), viewerRole, unmodded, impostor);
                    role = ResolveHideAndSeekRoleView(subject, viewer, role);
                    if (writer != null && writer.Length + 32 > 1200)
                        Flush();
                    if (writer == null)
                    {
                        writer = MessageWriter.Get(SendOption.Reliable);
                        writer.StartMessage(Tags.GameDataTo);
                        writer.Write(client.GameId);
                        writer.WritePacked(viewerId);
                    }
                    writer.StartMessage((byte)GameDataTypes.RpcFlag);
                    writer.WritePacked(subject.NetId);
                    writer.Write((byte)RpcCalls.SetRole);
                    new RpcSetRoleMessage(subject.NetId, role, InitialOverride(unmodded)).SerializeRpcValues(writer);
                    writer.EndMessage();
                    if (unmodded) RecordInitialRoleView(viewer, subject, role);
                    if (unmodded && viewer == subject) SHRRoleTypeUpdater.RecordAssigned((ExPlayerControl)subject, role);
                    count++;
                    Logger.Debug($"Initial role subject={subject.PlayerId} viewer={viewer.PlayerId} role={role}", "SHR.Assign");
                }
                Flush();
                if (unmodded)
                {
                    var recipient = client.GetClientFromCharacter(viewer);
                    if (StartIntroBeforeTasks(sharedPreparation, recipient?.IsReady == true,
                        recipient?.InScene == true, recipient?.Character == viewer))
                    {
                        SendInitialIntro(viewer, players, beforeTasks: true);
                        continue;
                    }
                    PendingIntros[viewer.PlayerId] = new(viewer, players, viewerId, client.GameId, assignmentGeneration);
                    Logger.Info($"Intro queued viewer={viewer.PlayerId} ready={recipient?.IsReady} inScene={recipient?.InScene}", "SHR.Assign");
                }
            }
            finally { writer?.Recycle(); }

            void Flush()
            {
                if (writer == null) return;
                writer.EndMessage();
                if (writer.Length > 1200) throw new InvalidOperationException("SHR role packet exceeds 1200 bytes.");
                client.SendOrDisconnect(writer);
                writer.Recycle();
                writer = null;
                Logger.Debug($"Initial roles sent viewer={viewer.PlayerId} count={count}", "SHR.Assign");
                count = 0;
            }
        }
    }

    [HarmonyPatch(typeof(InnerNetClient), nameof(InnerNetClient.Update))]
    public static class IntroReadyPatch
    {
        public static void Postfix(InnerNetClient __instance)
        {
            if (PendingIntros.Count == 0 || Capturing) return;
            if (__instance != AmongUsClient.Instance) return;
            if (!__instance.AmHost || !CanKeepPendingIntro(__instance.GameState)
                || __instance.IsGameOver || !ModeManager.IsMode(ModeId.SuperHostRoles))
            {
                PendingIntros.Clear();
                InitializingViewers.Clear();
                return;
            }
            if (__instance.GameState != InnerNetClient.GameStates.Started) return;
            foreach (var pair in PendingIntros.ToArray())
            {
                var request = pair.Value;
                var viewer = request.Viewer;
                if (request.Game != __instance.GameId || request.Generation != assignmentGeneration
                    || viewer == null || viewer.Data == null || viewer.Data.Disconnected
                    || AmongUsClient.Instance.GetClientIdFromCharacter(viewer) != request.ClientId)
                {
                    PendingIntros.Remove(pair.Key);
                    InitializingViewers.Remove(pair.Key);
                    continue;
                }
                var recipient = AmongUsClient.Instance.GetClientFromCharacter(viewer);
                if (recipient == null || !recipient.InScene || !recipient.IsReady || recipient.Character != viewer) continue;
                PendingIntros.Remove(pair.Key);
                Logger.Info($"Intro recipient ready viewer={viewer.PlayerId} client={request.ClientId}", "SHR.Assign");
                SendInitialIntro(viewer, request.Players.Where(p => p != null && p.Data != null && !p.Data.Disconnected).ToArray());
            }
        }
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnDisconnected))]
    public static class DisconnectIntroPatch { public static void Prefix() => Abort(); }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
    public static class EndIntroPatch { public static void Prefix() => Abort(); }

    internal static byte[] InitialRestorationOrder(byte[] players, byte viewer, byte host)
        => players.Distinct().OrderBy(id => id == viewer ? 0 : id == host ? 1 : 2).ToArray();

    private static void SendInitialIntro(PlayerControl viewer, PlayerControl[] players, bool beforeTasks = false)
    {
        var client = AmongUsClient.Instance;
        int id = client.GetClientIdFromCharacter(viewer);
        var anchor = players.FirstOrDefault(p => p.AmOwner);
        if (id < 0 || anchor == null) { InitializingViewers.Remove(viewer.PlayerId); return; }
        int generation = assignmentGeneration;
        int game = client.GameId;
        var byId = players.ToDictionary(p => p.PlayerId);
        var ordered = InitialRestorationOrder(players.Select(p => p.PlayerId).ToArray(), viewer.PlayerId, anchor.PlayerId)
            .Select(playerId => byId[playerId]).ToArray();
        var first = beforeTasks ? ordered : ordered.Take(4).ToArray();
        var remaining = ordered.Skip(first.Length).ToArray();
        var messages = new List<byte[]>();
        messages.Add(IntroMessage(writer =>
        {
            SHRMeetingChat.WriteInitialRoleState(writer, viewer, anchor, true);
            writer.StartMessage((byte)GameDataTypes.RpcFlag);
            writer.WritePacked(anchor.NetId);
            writer.Write((byte)RpcCalls.SetRole);
            new RpcSetRoleMessage(anchor.NetId, SHRMeetingChat.GetCurrentViewRole(viewer, anchor), true).SerializeRpcValues(writer);
            writer.EndMessage();
        }));
        foreach (var subject in first)
            messages.Add(IntroMessage(writer => SHRMeetingChat.WriteInitialRoleState(writer, viewer, subject, false)));
        SendIntroMessages(viewer, messages);
        if (HideAndSeekHiders.TryGetValue(viewer.PlayerId, out var start))
        {
            int leadTime = GameManager.Instance?.LogicOptions?.TryCast<LogicOptionsHnS>()?.GetCrewmateLeadTime() ?? 10;
            HideAndSeekHiders[viewer.PlayerId] = (start.Role, UnityEngine.Time.unscaledTime + UnityEngine.Mathf.Max(2, leadTime));
        }
        Logger.Info($"Initial intro released viewer={viewer.PlayerId} restored={first.Length} remaining={remaining.Length} beforeTasks={beforeTasks}", "SHR.Assign");
        if (remaining.Length == 0)
        {
            InitializingViewers.Remove(viewer.PlayerId);
            if (!beforeTasks) SHRTaskTransfer.SendInitialTasks(viewer);
            return;
        }
        new LateTask(() =>
        {
            if (AmongUsClient.Instance != client || client.GameId != game || generation != assignmentGeneration) return;
            try
            {
                if (!client.AmHost || client.GameState != InnerNetClient.GameStates.Started || client.IsGameOver
                    || !ModeManager.IsMode(ModeId.SuperHostRoles) || viewer == null || viewer.Data == null
                    || viewer.Data.Disconnected || client.GetClientIdFromCharacter(viewer) != id) return;
                var restore = remaining.Where(p => p != null && p.Data != null)
                    .Select(subject => IntroMessage(writer => SHRMeetingChat.WriteInitialRoleState(writer, viewer, subject, false))).ToArray();
                SendIntroMessages(viewer, restore);
                Logger.Info($"Initial intro fully restored viewer={viewer.PlayerId}", "SHR.Assign");
            }
            finally { InitializingViewers.Remove(viewer.PlayerId); }
            SHRTaskTransfer.SendInitialTasks(viewer);
        }, 0.75f, "SHR remaining intro players restore");
    }

    private static byte[] IntroMessage(Action<MessageWriter> write)
    {
        var writer = MessageWriter.Get(SendOption.Reliable);
        try { write(writer); return writer.ToByteArray(false); }
        finally { writer.Recycle(); }
    }

    private static void SendIntroMessages(PlayerControl viewer, IEnumerable<byte[]> messages)
    {
        var client = AmongUsClient.Instance;
        int id = client.GetClientIdFromCharacter(viewer);
        if (id < 0) return;
        MessageWriter packet = null;
        int packetCount = 0;
        int totalBytes = 0;
        int maxPacketBytes = 0;
        try
        {
            foreach (var message in messages)
            {
                if (message.Length + 16 > 1000) throw new InvalidOperationException("SHR initial player state exceeds 1000 bytes.");
                if (packet != null && packet.Length + message.Length > 1000) Flush();
                if (packet == null)
                {
                    packet = MessageWriter.Get(SendOption.Reliable);
                    packet.StartMessage(Tags.GameDataTo);
                    packet.Write(client.GameId);
                    packet.WritePacked(id);
                }
                packet.Write(message);
            }
            Flush();
        }
        finally
        {
            packet?.Recycle();
            Logger.Info($"Initial state sync map={GameOptionsManager.Instance?.CurrentGameOptions?.MapId} viewer={viewer.PlayerId} packets={packetCount} bytes={totalBytes} maxPacketBytes={maxPacketBytes}", "SHR.Assign");
        }

        void Flush()
        {
            if (packet == null) return;
            packet.EndMessage();
            int size = packet.Length;
            client.SendOrDisconnect(packet);
            packetCount++;
            totalBytes += size;
            maxPacketBytes = Math.Max(maxPacketBytes, size);
            packet.Recycle();
            packet = null;
        }
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSetRole))]
    public static class CaptureRolePatch
    {
        public static bool Prefix(PlayerControl __instance, RoleTypes roleType, bool canOverrideRole)
        {
            if (SHRAntiBlackout.RouteRoleUpdate(__instance, roleType, canOverrideRole)) return false;
            if (!Capturing || !ModeManager.IsMode(ModeId.SuperHostRoles) || !AmongUsClient.Instance.AmHost) return true;
            VanillaRoles[__instance.PlayerId] = roleType;
            __instance.StartCoroutine(__instance.CoSetRole(roleType, canOverrideRole));
            return false;
        }
    }
}
