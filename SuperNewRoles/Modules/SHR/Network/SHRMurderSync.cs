using Hazel;
using InnerNet;
using SuperNewRoles.Events.PCEvents;
using SuperNewRoles.Modules;
using SuperNewRoles.Modules.Compatibility;

namespace SuperNewRoles.Mode;

public static class SHRMurderSync
{
    internal static bool UsesVanillaResult(ModeId mode, bool isHost)
        => mode == ModeId.SuperHostRoles && isHost;

    internal static MurderResultFlags ResultFlags(bool protectedByGuardian)
        => MurderResultFlags.DecisionByHost | (protectedByGuardian
            ? MurderResultFlags.FailedProtected : MurderResultFlags.Succeeded);

    internal static bool ShouldSendDeath(bool officialAlreadyApplied, bool officialViewer)
        => !officialAlreadyApplied || !officialViewer;

    public static void Murder(ExPlayerControl source, ExPlayerControl target, bool explosion = false, FinalStatus? finalStatus = null, bool bypassGuards = false, bool officialAlreadyApplied = false)
    {
        var client = AmongUsClient.Instance;
        if (client == null || !UsesVanillaResult(CustomOptions.Categories.Categories.ModeOption, client.AmHost)
            || source?.Player == null || target?.Player == null || target.Data == null
            || target.Data.Disconnected || target.Data.IsDead) return;

        bool suicide = source == target;
        if (!suicide && !bypassGuards && SHRVentTrapEffects.IsStunned(source.Player)) return;
        if (!suicide && !bypassGuards && SHRJumpDancerAbility.IsJumping(source.Player)) return;
        if (!suicide && !bypassGuards && Roles.Crewmate.SquidSharedState.IsNoKillActive(source)) return;
        if (!suicide && !explosion && !finalStatus.HasValue
            && Patches.SetTargetPatch.IsMadKillerTeammate(source, target)) return;
        if (SHRWaveCannonController.BlocksAttack(SHRWaveCannonController.IsProtected(target), suicide, CustomDeathType.Kill)) return;
        if (!suicide && !bypassGuards && !TryKillEvent.Invoke(source, ref target, CustomDeathType.Kill).RefSuccess) return;
        if (target?.Player == null || target.Data == null || target.Data.Disconnected || target.Data.IsDead) return;
        if (source != target && !explosion && !finalStatus.HasValue
            && Patches.SetTargetPatch.IsMadKillerTeammate(source, target)) return;
        if (SHRWaveCannonController.BlocksAttack(SHRWaveCannonController.IsProtected(target), source == target, CustomDeathType.Kill)) return;
        var flags = ResultFlags(!suicide && !bypassGuards && target.Player.protectedByGuardianThisRound);
        PlayerControl actor = explosion ? target.Player : source.Player;
        if (flags.HasFlag(MurderResultFlags.Succeeded)) SHRSpawnPositionGuard.Capture(target, "murder");
        Logger.Info($"Before murder source={source.PlayerId} sourcePosition={source.GetTruePosition()} target={target.PlayerId} targetPosition={target.GetTruePosition()} flags={flags}", "SHR.Position");
        if (flags.HasFlag(MurderResultFlags.Succeeded) && SHRPrivatePlayerEffects.IsHidden(target))
            SHRPrivatePlayerEffects.HideInVent(target, false);
        if (officialAlreadyApplied || flags.HasFlag(MurderResultFlags.Succeeded) && SHRPrivatePlayerEffects.IsHidden(source))
        {
            foreach (var viewer in PlayerControl.AllPlayerControls)
            {
                if (viewer == null || viewer.AmOwner || viewer.Data == null || viewer.Data.Disconnected) continue;
                if (!ShouldSendDeath(officialAlreadyApplied, SNRProtocolCompatibility.IsOfficialPeer(viewer.PlayerId))) continue;
                int id = client.GetClientIdFromCharacter(viewer);
                if (id < 0) continue;
                Send(SHRPrivatePlayerEffects.IsHiddenFrom(source, viewer) ? target.Player : actor, id);
            }
        }
        else Send(actor, -1);
        actor.MurderPlayer(target.Player, flags);
        Logger.Info($"After local murder source={source.PlayerId} sourcePosition={source.GetTruePosition()} target={target.PlayerId} targetPosition={target.GetTruePosition()}", "SHR.Position");
        Logger.Debug($"Result source={source.PlayerId} target={target.PlayerId} flags={flags} explosion={explosion}", "SHR.Murder");
        if (!flags.HasFlag(MurderResultFlags.Succeeded)) return;
        TraceSettledPosition(target, "murder");
        FinalStatusManager.SetFinalStatus(target, finalStatus ?? (explosion
            ? (suicide ? FinalStatus.SelfBomb : FinalStatus.BombBySelfBomb) : FinalStatus.Kill));
        if (!suicide) MurderDataManager.AddMurderData(source, target);
        if (explosion && !suicide)
            target.GetAbility<Roles.Impostor.NekoKabochaRevenge>()?.OnSHRSpecialMurder(source, flags);

        void Send(PlayerControl visibleActor, int viewerId)
        {
            var writer = client.StartRpcImmediately(visibleActor.NetId, (byte)RpcCalls.MurderPlayer, SendOption.Reliable, viewerId);
            writer.WriteNetObject(target.Player);
            writer.Write((int)flags);
            client.FinishRpcImmediately(writer);
        }
    }

    internal static void TraceSettledPosition(ExPlayerControl player, string reason)
    {
        var client = AmongUsClient.Instance;
        if (client?.AmHost != true || player?.Data == null) return;
        int game = client.GameId;
        new LateTask(() =>
        {
            if (AmongUsClient.Instance != client || client.GameId != game || client.IsGameOver
                || client.GameState != InnerNetClient.GameStates.Started || player?.Data == null
                || player.Data.Disconnected || ExPlayerControl.ById(player.PlayerId) != player) return;
            Logger.Info($"Settled after {reason} player={player.PlayerId} role={player.Role} position={player.GetTruePosition()} dead={player.Data.IsDead} sequence={player.NetTransform?.lastSequenceId}", "SHR.Position");
        }, 0.8f, "SHR position after role or death");
    }
}
