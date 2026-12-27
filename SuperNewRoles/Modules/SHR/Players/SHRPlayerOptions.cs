using AmongUs.GameOptions;
using System;
using AmongUs.InnerNet.GameDataMessages;
using Hazel;
using InnerNet;
using SuperNewRoles.Modules;
using SuperNewRoles.Modules.Compatibility;
using SuperNewRoles.Patches;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.Crewmate;
using SuperNewRoles.Roles.Impostor;
using SuperNewRoles.Roles.Neutral;

namespace SuperNewRoles.Mode;

public static class SHRPlayerOptions
{
    internal static uint KillResetTarget(uint attackerNetId, uint? protectedTargetNetId)
        => protectedTargetNetId ?? attackerNetId;

    internal static void WriteResetSequence(bool resetKill, bool resetAbility, RoleTypes? controlRole,
        Action writeOptions, Action<RoleTypes> writeRole, Action writeKillReset, Action writeAbilityReset, Action restoreOptions)
    {
        writeOptions();
        if (controlRole.HasValue)
        {
            writeRole(RoleTypes.Impostor);
            if (controlRole.Value != RoleTypes.Impostor) writeRole(controlRole.Value);
        }
        if (resetKill) writeKillReset();
        if (resetAbility) writeAbilityReset();
        if (resetAbility || resetKill) restoreOptions();
    }

    internal static bool IsVanillaGuest(PlayerControl player)
        => player != null && !player.AmOwner && player.Data != null && !player.Data.Disconnected
            && (!SyncVersion.VersionData.VersionMap.TryGetValue(player.PlayerId, out string version)
                || string.IsNullOrEmpty(version) || SNRProtocolCompatibility.UsesNativeControls(player));

    public static float KillCooldown(ExPlayerControl player)
        => player.Role == RoleId.OrientalShaman ? player.GetAbility<OrientalShamanAbility>()?.Data.servantCooldown ?? 0f
            : SHRNeutralActionAbility.UsesKillInput(player.Role) ? player.GetAbility<SHRNeutralActionAbility>()?.Cooldown ?? AbilityCooldown(player)
            : player.Role == RoleId.BlackHatHacker ? player.GetAbility<BlackHatHackerAbility>()?.Data.HackCooldown ?? 0f
            : SHRCrewActionAbility.UsesGiftKill(player.Role) ? player.GetAbility<SantaAbility>()?.GiftCooldown ?? 0f
            : player.Role == RoleId.Chief ? SHRCrewRoleAbility.Cooldown(player.Role)
            : player.Role == RoleId.Rocket ? player.GetAbility<SHRRocketAbility>()?.Remaining ?? Rocket.RocketInitialGrabCooldown
            : player.Role == RoleId.DoubleKiller ? DoubleKiller.DoubleKillerMainKillCooldown
            : player.Role == RoleId.DarkKiller ? DarkKillerCooldown(ModHelpers.IsElectrical(),
                GameManager.Instance.LogicOptions.currentGameOptions.GetFloat(FloatOptionNames.KillCooldown), DarkKiller.DarkKillerKillCoolTime)
            : player.GetAbility<DoppelgangerAbility>()?.SHRKillCooldown
            ?? player.GetAbility<EvilGamblerAbility>()?.SHRKillCooldown
            ?? player.GetAbility<CustomKillButtonAbility>()?.DefaultTimer
            ?? GameManager.Instance.LogicOptions.currentGameOptions.GetFloat(FloatOptionNames.KillCooldown);

    internal static float DarkKillerCooldown(bool electrical, float vanillaCooldown, float darkCooldown)
        => electrical ? darkCooldown : vanillaCooldown;

    public static float AbilityCooldown(ExPlayerControl player) => player.Role switch
    {
        RoleId.RemoteSheriff => player.GetAbility<RemoteSheriffAbility>()?.Remaining ?? RemoteSheriff.RemoteSheriffCooldown,
        RoleId.EvilHacker => SHREvilHackerAbility.AdminCooldown,
        RoleId.Pusher => player.GetAbility<SHRPusherAbility>()?.Remaining ?? Pusher.PusherCooldown,
        RoleId.Rocket => 0.001f,
        RoleId.Banshee => player.GetAbility<SHRBansheeAbility>()?.Remaining ?? Banshee.BansheeWhisperCooldown,
        RoleId.Conjurer => player.GetAbility<SHRConjurerAbility>()?.Remaining ?? Conjurer.ConjurerBeaconCooldown,
        RoleId.BlackHatHacker => player.GetAbility<SHRBlackHatHackerAbility>()?.Remaining ?? 0.35f,
        RoleId.OrientalShaman or RoleId.ShermansServant => player.GetAbility<SHRShamanAbility>()?.Remaining ?? 0f,
        RoleId.WaveCannonJackal => player.GetAbility<WaveCannonAbility>()?.SHRController?.InputCooldown ?? WaveCannonJackal.WaveCannonJackalCooldown,
        RoleId.MadRaccoon => player.GetAbility<SHRMadRaccoonAbility>() is { Active: false } raccoon ? raccoon.Remaining
            : SuperNewRoles.Roles.Madmates.MadRaccoon.MadRaccoonShapeshiftCooldown,
        RoleId.Squid => player.GetAbility<SHRSquidAbility>()?.Remaining ?? SuperNewRoles.Roles.Crewmate.Squid.SquidCoolTime,
        RoleId.VentTrapper => player.GetAbility<SHRVentTrapperAbility>()?.Remaining ?? SuperNewRoles.Roles.CrewMate.VentTrapper.VentTrapperCoolTime,
        RoleId.JumpDancer => player.GetAbility<SHRJumpDancerAbility>()?.Remaining ?? SuperNewRoles.Roles.Crewmate.JumpDancer.JumpDancerCoolTime,
        RoleId.Psychometrist => player.GetAbility<SHRPsychometristAbility>()?.Remaining ?? SuperNewRoles.Roles.Crewmate.Psychometrist.PsychometristCoolTime,
        _ when SHRNeutralActionAbility.Supports(player.Role) => player.GetAbility<SHRNeutralActionAbility>()?.AbilityRemaining ?? 0f,
        _ when SHRCrewActionAbility.Supports(player.Role) => player.GetAbility<SHRCrewActionAbility>()?.Remaining ?? 0f,
        _ when SHRCrewBoostAbility.Supports(player.Role) => player.GetAbility<SHRCrewBoostAbility>()?.InputCooldown ?? 0f,
        _ when SHRCrewRoleAbility.Supports(player.Role) => player.GetAbility<SHRCrewRoleAbility>()?.RemainingCooldown
            ?? SHRCrewRoleAbility.Cooldown(player.Role),
        _ when SHRBatchRoleAbility.Supports(player.Role) => player.GetAbility<SHRBatchRoleAbility>()?.RemainingCooldown
            ?? SHRBatchRoleAbility.DefaultCooldown(player.Role),
        RoleId.Jackal => player.GetAbility<JackalAbility>()?.JackData.SidekickCooldown ?? 0f,
        RoleId.SelfBomber => SelfBomber.SelfBomberCooldown,
        RoleId.Samurai => Samurai.SamuraiKillCooldown,
        RoleId.WaveCannon => player.GetAbility<WaveCannonAbility>()?.SHRController?.InputCooldown ?? WaveCannon.WaveCannonCooldown,
        RoleId.SerialKiller => player.GetAbility<SuicideTimerAbility>()?.NativeCooldown ?? 0f,
        RoleId.SideKiller => SideKiller.SideKillerKillCooldown,
        RoleId.Penguin => player.GetAbility<PenguinAbility>()?.SHRAbilityCooldown ?? Penguin.PenguinCooldown,
        RoleId.SuicideWisher => SuicideWisher.SuicideWisherCoolTime,
        RoleId.Doppelganger => Doppelganger.DoppelgangerCoolTime,
        RoleId.Camouflager => player.GetAbility<CamouflagerAbility>()?.SHRController?.RemainingCooldown ?? Camouflager.CamouflagerCoolTime,
        _ => 0f,
    };

    public static void Send(PlayerControl player, float? abilityCooldown = null, float? killCooldown = null,
        bool resetAbility = false, bool resetKill = false, float? playerSpeed = null, RoleTypes? controlRole = null,
        PlayerControl protectedTarget = null)
    {
        var client = AmongUsClient.Instance;
        if (client == null || !client.AmHost || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || !IsVanillaGuest(player)) return;
        if (SHRRoleAssignment.HoldingHideAndSeekControls(player))
        {
            if (controlRole.HasValue) SHRRoleTypeUpdater.RequestUpdate((ExPlayerControl)player);
            controlRole = null;
            resetKill = false;
        }
        int id = client.GetClientIdFromCharacter(player);
        if (id < 0) return;
        var manager = GameManager.Instance;
        if (manager?.LogicOptions?.currentGameOptions == null) return;
        var factory = manager.LogicOptions.gameOptionsFactory;
        var options = factory.FromBytes(factory.ToBytes(manager.LogicOptions.currentGameOptions,
            AprilFoolsMode.IsAprilFoolsModeToggledOn));
        options.SetBool(BoolOptionNames.GhostsDoTasks, true);
        ExPlayerControl ex = player;
        SHRResetTransport.CooldownReset pendingReset = default;
        if (resetKill || resetAbility)
        {
            pendingReset = SHRResetTransport.IncludePendingReset(player, new(
                resetKill ? killCooldown ?? KillCooldown(ex) : null,
                resetAbility ? abilityCooldown ?? AbilityCooldown(ex) : null, protectedTarget));
            resetKill = pendingReset.Kill.HasValue;
            resetAbility = pendingReset.Ability.HasValue;
            if (resetKill) killCooldown = pendingReset.Kill;
            if (resetAbility) abilityCooldown = pendingReset.Ability;
            protectedTarget = pendingReset.ProtectedTarget;
        }
        if (SHRNeutralRoleAbility.Supports(ex.Role) && (SHRNeutralRoleAbility.VentEnabled(ex.Role) || ex.Role is RoleId.SchrodingersCat or RoleId.Safecracker && ex.CanUseVent()))
        {
            options.SetFloat(FloatOptionNames.EngineerCooldown, 0.001f);
            options.SetFloat(FloatOptionNames.EngineerInVentMaxTime, 0f);
        }
        if (ex.Role == RoleId.OrientalShaman && ex.GetAbility<OrientalShamanAbility>() is { } shaman)
        {
            options.SetFloat(FloatOptionNames.EngineerCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? shaman.Data.ventCooldown));
            options.SetFloat(FloatOptionNames.EngineerInVentMaxTime, UnityEngine.Mathf.Max(0.001f, shaman.Data.ventDuration));
        }
        if (ex.Role == RoleId.ShermansServant)
        {
            options.SetFloat(FloatOptionNames.EngineerCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
            options.SetFloat(FloatOptionNames.EngineerInVentMaxTime, 0f);
        }
        if (SHRBalancerVotes.NativeVotingTime is { } votingTime) options.SetInt(Int32OptionNames.VotingTime, votingTime);
        if (SHRBalancerVotes.NativeDiscussionTime is { } discussionTime) options.SetInt(Int32OptionNames.DiscussionTime, discussionTime);
        if (ex.GetAbility<KnowVoteAbility>() is { } vote) options.SetBool(BoolOptionNames.AnonymousVotes, vote.IsAnonymousVotes());
        if ((SHRCrewRoleAbility.HasCrewImpostorControls(ex.Role) || (SHRNeutralRoleAbility.UsesImpostorControls(ex.Role) || SHRCatSupport.UsesImpostorControls(ex)
            || SHRHackerMadmateAbility.HasImpostorControls(ex.Role)
            || ex.GetAbility<SHRSafecrackerAbility>()?.UsesImpostorControls == true) && !ex.HasImpostorVision()) && ShipStatus.Instance != null)
        {
            float radius = UnityEngine.Mathf.Lerp(ShipStatus.Instance.MinLightRadius, ShipStatus.Instance.MaxLightRadius,
                SHRMadKillerSupport.LightFraction());
            options.SetFloat(FloatOptionNames.ImpostorLightMod, options.GetFloat(FloatOptionNames.CrewLightMod)
                * radius / UnityEngine.Mathf.Max(0.001f, ShipStatus.Instance.MaxLightRadius));
        }
        if (ex.Role is RoleId.Technician or RoleId.SilverBullet)
        {
            options.SetFloat(FloatOptionNames.EngineerCooldown, 0.001f);
            options.SetFloat(FloatOptionNames.EngineerInVentMaxTime, 0f);
        }
        if (ex.Role is RoleId.ToiletFan or RoleId.Squid or RoleId.JumpDancer || SHRCrewBoostAbility.UsesEngineer(ex.Role) || SHRCrewActionAbility.UsesEngineer(ex.Role))
        {
            options.SetFloat(FloatOptionNames.EngineerCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
            options.SetFloat(FloatOptionNames.EngineerInVentMaxTime, 0f);
        }
        if (ex.Role == RoleId.VentTrapper)
        {
            options.SetFloat(FloatOptionNames.EngineerCooldown, ex.CanUseVent() ? 0.001f : UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
            options.SetFloat(FloatOptionNames.EngineerInVentMaxTime, 0f);
        }
        if (ex.Role == RoleId.VampireDependent && Vampire.VampireDependentHasReverseVision && ShipStatus.Instance != null)
        {
            float radius = SHRVampireRestrictions.DependentVisionRadius(SHRMadKillerSupport.LightFraction(),
                ShipStatus.Instance.MinLightRadius, ShipStatus.Instance.MaxLightRadius,
                options.GetFloat(FloatOptionNames.CrewLightMod), options.GetFloat(FloatOptionNames.ImpostorLightMod),
                Vampire.VampireDependentHasImpostorVisionInLightsoff);
            options.SetFloat(FloatOptionNames.ImpostorLightMod, radius / UnityEngine.Mathf.Max(0.001f, ShipStatus.Instance.MaxLightRadius));
        }
        bool taskerTracker = ex.Role == RoleId.Tasker && Tasker.TaskerCanKill
            && ex.GetAbility<SHRTestRoleAbility>()?.TaskerImpostor != true;
        if (taskerTracker)
        {
            options.SetFloat(FloatOptionNames.TrackerCooldown,
                UnityEngine.Mathf.Max(0.001f, killCooldown ?? SHRKillRequests.RemainingCooldown(player)));
            options.SetFloat(FloatOptionNames.TrackerDuration, 0f);
            if (resetKill) resetAbility = true;
        }
        if ((ex.Role == RoleId.MadKiller || ex.GetAbility<SHRHackerMadmateAbility>() != null) && ShipStatus.Instance != null)
        {
            float light = SHRMadKillerSupport.LightFraction();
            float radius = UnityEngine.Mathf.Lerp(ShipStatus.Instance.MinLightRadius, ShipStatus.Instance.MaxLightRadius, light);
            bool impostorVision = ex.HasImpostorVision();
            if (impostorVision)
                options.SetFloat(FloatOptionNames.CrewLightMod, SHRHackerMadmateAbility.CrewVision(true,
                    options.GetFloat(FloatOptionNames.CrewLightMod), options.GetFloat(FloatOptionNames.ImpostorLightMod),
                    ShipStatus.Instance.MinLightRadius, ShipStatus.Instance.MaxLightRadius, light));
            else
                options.SetFloat(FloatOptionNames.ImpostorLightMod, options.GetFloat(FloatOptionNames.CrewLightMod)
                    * radius / UnityEngine.Mathf.Max(0.001f, ShipStatus.Instance.MaxLightRadius));
            options.SetFloat(FloatOptionNames.EngineerCooldown, 0.001f);
            options.SetFloat(FloatOptionNames.EngineerInVentMaxTime, 0f);
        }
        if (SHRNeutralRoleAbility.Supports(ex.Role) && !SHRNeutralRoleAbility.UsesImpostorControls(ex.Role) && !SHRCatSupport.UsesImpostorControls(ex)
            && ex.GetAbility<SHRSafecrackerAbility>()?.UsesImpostorControls != true
            && ex.HasImpostorVision() && ShipStatus.Instance != null)
            options.SetFloat(FloatOptionNames.CrewLightMod, SHRHackerMadmateAbility.CrewVision(true,
                options.GetFloat(FloatOptionNames.CrewLightMod), options.GetFloat(FloatOptionNames.ImpostorLightMod),
                ShipStatus.Instance.MinLightRadius, ShipStatus.Instance.MaxLightRadius, SHRMadKillerSupport.LightFraction()));
        if (ex.GetAbility<WaveCannonAbility>()?.SHRController?.Busy == true) playerSpeed = 0.0001f;
        if (ex.GetAbility<SHRVentTrapperAbility>()?.Planting == true) playerSpeed = 0.0001f;
        if (ex.GetAbility<SHRPsychometristAbility>()?.FreezesMovement == true) playerSpeed = 0.0001f;
        if (ex.GetAbility<BulletAbility>()?.SHRLoaded == true) playerSpeed = 0.0001f;
        if (ex.GetAbility<SHRSquidAbility>() is { Boosting: true } squid)
            playerSpeed = options.GetFloat(FloatOptionNames.PlayerSpeedMod) * squid.SpeedMultiplier;
        if (ex.GetAbility<SHRCrewBoostAbility>()?.Active == true)
        {
            if (ex.Role is RoleId.SpeedBooster or RoleId.EvilSpeedBooster)
                playerSpeed = options.GetFloat(FloatOptionNames.PlayerSpeedMod) * (ex.Role == RoleId.SpeedBooster
                    ? SuperNewRoles.Roles.Crewmate.SpeedBooster.SpeedBoosterMultiplier : EvilSpeedBooster.EvilSpeedBoosterMultiplier);
            if (ex.Role == RoleId.WiseMan) playerSpeed = 0.0001f;
            if (ex.Role == RoleId.Lighter && ShipStatus.Instance != null)
                options.SetFloat(FloatOptionNames.CrewLightMod, SHRCrewBoostAbility.LighterCrewVision(
                    SuperNewRoles.Roles.Crewmate.Lighter.LighterRadius, ShipStatus.Instance.MinLightRadius,
                    ShipStatus.Instance.MaxLightRadius, SHRMadKillerSupport.LightFraction()));
        }
        if (PenguinAbility.IsDragged(ex) || SHRRocketFlight.IsFlying(ex) || SHRNunPlatform.IsPassenger(ex) || SHRFlightSync.IsFlying(ex)
            || ex.GetAbility<SHREvilHackerAbility>()?.FreezesMovement == true || ex.GetAbility<SHRBlackHatHackerAbility>()?.FreezesMovement == true) playerSpeed = 0.0001f;
        if (playerSpeed.HasValue) options.SetFloat(FloatOptionNames.PlayerSpeedMod, playerSpeed.Value);
        if (SHRVentTrapEffects.IsStunned(player)) options.SetFloat(FloatOptionNames.PlayerSpeedMod, 0.0001f);
        if (SHRJumpDancerAbility.IsJumping(player)) options.SetFloat(FloatOptionNames.PlayerSpeedMod, 0.0001f);
        float clergyVision = SHRClergyVision.ForPlayer(ex);
        if (clergyVision != 1f)
        {
            options.SetFloat(FloatOptionNames.CrewLightMod, options.GetFloat(FloatOptionNames.CrewLightMod) * clergyVision);
            options.SetFloat(FloatOptionNames.ImpostorLightMod, options.GetFloat(FloatOptionNames.ImpostorLightMod) * clergyVision);
        }
        if (ex.IsAlive() && SuperNewRoles.Roles.Crewmate.SquidSharedState.IsObstructed(ex) && ShipStatus.Instance != null)
        {
            float vision = SuperNewRoles.Roles.Crewmate.Squid.SquidDownVision;
            options.SetFloat(FloatOptionNames.ImpostorLightMod, vision);
            options.SetFloat(FloatOptionNames.CrewLightMod, SHRCrewBoostAbility.LighterCrewVision(vision,
                ShipStatus.Instance.MinLightRadius, ShipStatus.Instance.MaxLightRadius, SHRMadKillerSupport.LightFraction()));
        }
        float kill = UnityEngine.Mathf.Max(0.001f, ex.GetAbility<SHRBansheeAbility>()?.KillInputRemaining ?? killCooldown ?? KillCooldown(ex));
        options.SetFloat(FloatOptionNames.KillCooldown, resetKill ? kill * 2f : kill);
        if (SHRNeutralActionAbility.Supports(ex.Role) || SHRBatchRoleAbility.HasPhantom(ex.Role) || ex.Role is RoleId.Banshee or RoleId.Conjurer or RoleId.Doorr or RoleId.EvilScientist or RoleId.NiceScientist or RoleId.Rocket or RoleId.Pusher or RoleId.Nun or RoleId.EvilHacker or RoleId.BlackHatHacker or RoleId.WaveCannonJackal)
            options.SetFloat(FloatOptionNames.PhantomCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
        if (ex.Role == RoleId.RemoteSheriff)
        {
            options.SetFloat(FloatOptionNames.ShapeshifterCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
            options.SetFloat(FloatOptionNames.ShapeshifterDuration, 1f);
        }
        if (ex.Role == RoleId.ShiftActor)
        {
            options.SetFloat(FloatOptionNames.ShapeshifterCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
            options.SetFloat(FloatOptionNames.ShapeshifterDuration, ShiftActor.ShiftActorDuration);
        }
        if (ex.Role is RoleId.EvilSpeedBooster)
            options.SetFloat(FloatOptionNames.ShapeshifterCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
        if (ex.Role == RoleId.Doppelganger)
        {
            options.SetFloat(FloatOptionNames.ShapeshifterCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
            options.SetFloat(FloatOptionNames.ShapeshifterDuration, Doppelganger.DoppelgangerDurationTime);
        }
        if (ex.Role == RoleId.MadRaccoon)
        {
            options.SetFloat(FloatOptionNames.ShapeshifterCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
            options.SetFloat(FloatOptionNames.ShapeshifterDuration, SuperNewRoles.Roles.Madmates.MadRaccoon.MadRaccoonShapeshiftDuration);
        }
        if (ex.Role is RoleId.Jackal or RoleId.SelfBomber or RoleId.Samurai or RoleId.WaveCannon or RoleId.SideKiller or RoleId.Penguin or RoleId.SuicideWisher or RoleId.Camouflager)
            options.SetFloat(FloatOptionNames.PhantomCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
        if (ex.Role == RoleId.SerialKiller)
            options.SetFloat(FloatOptionNames.ShapeshifterCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
        if (ex.Role is RoleId.Cupid or RoleId.Truelover)
            options.SetFloat(FloatOptionNames.ShapeshifterCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
        if (ex.Role is RoleId.OrientalShaman or RoleId.ShermansServant)
            options.SetFloat(FloatOptionNames.PhantomCooldown, UnityEngine.Mathf.Max(0.001f, abilityCooldown ?? AbilityCooldown(ex)));
        float protectionDuration = options.GetFloat(FloatOptionNames.ProtectionDurationSeconds);
        if (resetAbility) options.SetFloat(FloatOptionNames.ProtectionDurationSeconds, 0f);

        int logicIndex = -1;
        for (int i = 0; i < manager.LogicComponents.Count; i++)
            if (manager.LogicComponents[i]?.TryCast<LogicOptions>() != null) { logicIndex = i; break; }
        if (logicIndex < 0) return;

        var delivery = SendOption.Reliable;
        var writer = MessageWriter.Get(delivery);
        var resetWriter = resetKill || resetAbility ? MessageWriter.Get(SendOption.None) : null;
        byte[] restoration = null;
        try
        {
            writer.StartMessage(Tags.GameDataTo);
            writer.Write(client.GameId);
            writer.WritePacked(id);
            if (resetWriter != null) OpenPacket(resetWriter);
            WriteResetSequence(resetKill, resetAbility, controlRole, WriteOptions, WriteRole, () =>
            {
                StartResetRpc(RpcCalls.MurderPlayer);
                resetWriter.WritePacked(KillResetTarget(player.NetId, protectedTarget?.NetId));
                resetWriter.Write((int)MurderResultFlags.FailedProtected);
                resetWriter.EndMessage();
            }, () =>
            {
                StartResetRpc(RpcCalls.ProtectPlayer);
                resetWriter.WriteNetObject(player);
                resetWriter.Write(0);
                resetWriter.EndMessage();
            }, () =>
            {
                options.SetFloat(FloatOptionNames.KillCooldown, UnityEngine.Mathf.Max(0.001f, KillCooldown(ex)));
                options.SetFloat(FloatOptionNames.ProtectionDurationSeconds, protectionDuration);
                if (ex.Role == RoleId.OrientalShaman && ex.GetAbility<OrientalShamanAbility>() is { } originalShaman)
                    options.SetFloat(FloatOptionNames.EngineerCooldown, UnityEngine.Mathf.Max(0.001f, originalShaman.Data.ventCooldown));
                var restoreWriter = MessageWriter.Get(SendOption.Reliable);
                try
                {
                    OpenPacket(restoreWriter);
                    WriteOptionsTo(restoreWriter);
                    restoreWriter.EndMessage();
                    restoration = restoreWriter.ToByteArray(false);
                }
                finally { restoreWriter.Recycle(); }
            });
            writer.EndMessage();
            if (resetWriter != null)
            {
                resetWriter.EndMessage();
                client.SendOrDisconnect(writer);
                SHRResetTransport.Schedule(player, resetWriter.ToByteArray(false), restoration, pendingReset);
            }
            else if (controlRole.HasValue)
            {
                SHRResetTransport.Cancel(player);
                client.SendOrDisconnect(writer);
            }
            else if (!SHRResetTransport.QueueOptions(player, writer.ToByteArray(false))) client.SendOrDisconnect(writer);

            void OpenPacket(MessageWriter output)
            {
                output.StartMessage(Tags.GameDataTo);
                output.Write(client.GameId);
                output.WritePacked(id);
            }
            void StartResetRpc(RpcCalls call)
            {
                resetWriter.StartMessage((byte)GameDataTypes.RpcFlag);
                resetWriter.WritePacked(player.NetId);
                resetWriter.Write((byte)call);
            }

            void WriteOptions() => WriteOptionsTo(writer);
            void WriteOptionsTo(MessageWriter output)
            {
                output.StartMessage(1);
                output.WritePacked(manager.NetId);
                output.StartMessage((byte)logicIndex);
                output.WriteBytesAndSize(factory.ToBytes(options, AprilFoolsMode.IsAprilFoolsModeToggledOn));
                output.EndMessage();
                output.EndMessage();
            }
            void StartRpc(RpcCalls call)
            {
                writer.StartMessage((byte)GameDataTypes.RpcFlag);
                writer.WritePacked(player.NetId);
                writer.Write((byte)call);
            }
            void WriteRole(RoleTypes role)
            {
                StartRpc(RpcCalls.SetRole);
                new RpcSetRoleMessage(player.NetId, role, true).SerializeRpcValues(writer);
                writer.EndMessage();
            }
        }
        finally { writer.Recycle(); resetWriter?.Recycle(); }
        Logger.Debug($"Options player={player.PlayerId} kill={kill} ability={abilityCooldown ?? AbilityCooldown(ex)} resetAbility={resetAbility} resetKill={resetKill}"
            + $" speed={options.GetFloat(FloatOptionNames.PlayerSpeedMod)} position={player.GetTruePosition()}"
            + $" hostMoveable={player.moveable} hostPhysics={player.MyPhysics?.enabled} hostVent={player.inVent}"
            + $" hostWalkingToVent={player.walkingToVent} hostLadder={player.onLadder} hostPlatform={player.inMovingPlat}"
            + $" initializing={SHRRoleAssignment.IsInitializing(player)} delivery={delivery}", "SHR.Controls");
    }
}
