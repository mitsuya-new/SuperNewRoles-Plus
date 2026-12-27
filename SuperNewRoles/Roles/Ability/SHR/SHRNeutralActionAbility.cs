using System;
using AmongUs.GameOptions;
using InnerNet;
using SuperNewRoles.CustomOptions.Categories;
using SuperNewRoles.Events;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.Ability.CustomButton;
using SuperNewRoles.Roles.Neutral;
using UnityEngine;

namespace SuperNewRoles.Mode;

public sealed class SHRNeutralActionAbility : AbilityBase
{
    private float readyAt;
    private bool initialized;
    private ExPlayerControl douseTarget;
    private float douseEnds;
    private RoleTypes lastControlRole = RoleTypes.Phantom;
    private bool ActionAvailable => Player.Role switch
    {
        RoleId.PartTimer => Player.GetAbility<PartTimerAbility>()?.Employer == null,
        RoleId.Cupid or RoleId.Truelover => Player.GetAbility<CreateLoversAbility>()?.Created != true,
        RoleId.PavlovsOwner => Player.GetAbility<PavlovsOwnerAbility>()?.CanCreateSHR == true,
        _ => true,
    };
    internal RoleTypes ControlRole => ControlRoleFor(Player.Role, ActionAvailable);
    internal static RoleTypes ControlRoleFor(RoleId role, bool available)
        => !available && role is RoleId.PartTimer or RoleId.Cupid or RoleId.Truelover or RoleId.PavlovsOwner
            ? RoleTypes.Crewmate : role is RoleId.Cupid or RoleId.Truelover ? RoleTypes.Shapeshifter
            : role is RoleId.PartTimer or RoleId.FalseCharges or RoleId.PavlovsOwner ? RoleTypes.Impostor : RoleTypes.Phantom;
    internal static bool UsesKillInput(RoleId role) => role is RoleId.PartTimer or RoleId.FalseCharges or RoleId.Cupid or RoleId.Truelover or RoleId.PavlovsOwner or RoleId.Arsonist;
    internal float AbilityRemaining => Player.GetAbility<CreateLoversAbility>() is { Created: false, _enabledTimeLimit: true } lovers ? lovers.TimeRemaining : Remaining;
    internal static bool Supports(RoleId role) => role is RoleId.PartTimer or RoleId.FalseCharges or RoleId.Cupid or RoleId.Truelover or RoleId.Arsonist or RoleId.PavlovsOwner;
    internal float Remaining => douseTarget == null && Player.GetAbility<ArsonistAbility>()?.CanIgniteSHR == true ? 0f
        : Math.Max(0f, (douseTarget != null ? douseEnds : readyAt) - Time.unscaledTime);
    internal float Cooldown => Player.Role switch
    {
        RoleId.PartTimer => Player.GetAbility<PartTimerAbility>()?.DefaultTimer ?? PartTimer.PartTimerInitialCooldown,
        RoleId.FalseCharges => FalseCharges.FalseChargesCoolTime,
        RoleId.Cupid => Cupid.CupidCoolTime,
        RoleId.Truelover => Truelover.TrueLoverCoolTime,
        RoleId.Arsonist => Arsonist.ArsonistDouseCooldown,
        RoleId.PavlovsOwner => PavlovsOwner.PavlovsOwnerSidekickCooldown,
        _ => 0f,
    };

    internal static void AttachIfSupported(ExPlayerControl player)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || !SHRPlayerOptions.IsVanillaGuest(player.Player) || !Supports(player.Role)
            || player.GetAbility<SHRNeutralActionAbility>() != null) return;
        player.AttachAbility(new SHRNeutralActionAbility(), new AbilityParentRole(player, player.roleBase));
    }

    public override void AttachToAlls()
    {
        if (Player.Role == RoleId.Arsonist)
            Player.AttachAbility(new SHRAbilityTriggerAbility(SHRAbilityTrigger.Phantom, _ => Ignite(),
                () => initialized && Player.IsAlive() && Player.GetAbility<ArsonistAbility>()?.CanIgniteSHR == true), new AbilityParentAbility(this));
        SubscribeWithAbility(FixedUpdateEvent.Instance, Tick);
        SubscribeWithAbility(WrapUpEvent.Instance, _ => Reset(false));
    }

    internal bool TryUseKill(ExPlayerControl target)
    {
        if (!UsesKillInput(Player.Role) || !initialized || !ActionAvailable || !SHRAbilityTriggerPatches.CanActivate(Player.Player)
            || Remaining > 0f || douseTarget != null || !IsValidKillTarget(target)) return false;
        bool used = Player.Role switch
        {
            RoleId.PartTimer => Player.GetAbility<PartTimerAbility>()?.TryEmploySHR(target) == true,
            RoleId.FalseCharges => Player.GetAbility<FalseChargesAbility>()?.TryUseSHR(target) == true,
            RoleId.Cupid or RoleId.Truelover => Player.GetAbility<CreateLoversAbility>()?.TryUseSHR(target) == true,
            RoleId.Arsonist => StartDousing(target),
            RoleId.PavlovsOwner => Player.GetAbility<PavlovsOwnerAbility>()?.SidekickAbility?.TryCreateSidekick(target) == true,
            _ => false,
        };
        if (!used) return false;
        readyAt = Time.unscaledTime + (douseTarget != null ? Arsonist.ArsonistDouseDuration : Cooldown);
        SHRKillRequests.SetRemainingCooldown(Player.Player, Remaining);
        RefreshControlRole();
        SHRRoleNameDisplay.Refresh();
        return true;
    }

    private bool IsValidKillTarget(ExPlayerControl target)
        => target?.Data != null && target != Player && target.IsAlive() && !target.Data.Disconnected
            && !target.Player.inVent && !target.Player.onLadder && !target.Player.inMovingPlat
            && Vector2.Distance(Player.GetTruePosition(), target.GetTruePosition()) <= GameManager.Instance.LogicOptions.GetKillDistance() + 0.5f
            && !PhysicsHelpers.AnythingBetween(Player.GetTruePosition(), target.GetTruePosition(), Constants.ShipAndObjectsMask, false)
            && (Player.GetAbility<CreateLoversAbility>()?.CanTargetSHR(target)
                ?? Player.GetAbility<PartTimerAbility>()?.IsTargetable?.Invoke(target)
                ?? Player.GetAbility<PavlovsOwnerAbility>()?.SidekickAbility?.CanCreateSidekickFor(target)
                ?? (Player.Role != RoleId.Arsonist || Player.GetAbility<ArsonistAbility>()?.IsDousedSHR(target) == false));

    private void RefreshControlRole()
    {
        var role = ControlRole;
        if (lastControlRole == role || !Player.IsAlive()) return;
        lastControlRole = role;
        SHRRoleTypeUpdater.RequestUpdate(Player);
    }

    private void Reset(bool initial)
    {
        douseTarget = null;
        readyAt = Time.unscaledTime + (initial ? SHRKillRequests.InitialCooldown(Cooldown, GameSettingOptions.InitialCooldown) : Cooldown);
        SHRKillRequests.SetRemainingCooldown(Player.Player, Remaining);
        SHRPlayerOptions.Send(Player.Player, abilityCooldown: AbilityRemaining, resetAbility: Player.IsAlive());
    }

    private void Tick()
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started || AmongUsClient.Instance.IsGameOver
            || Player?.Data == null || Player.Data.Disconnected || !SHRGameLifecycle.IsReady) return;
        if (!initialized)
        {
            if (Player.GetAbility<CreateLoversAbility>() is { _enabledTimeLimit: true }
                && !SHRGameLifecycle.CanTickPlayerTimer(Player.Player)) return;
            initialized = true;
            Reset(true);
        }
        if (Player.IsAlive() && MeetingHud.Instance == null && ExileController.Instance == null && !SHRAntiBlackout.Active && !Player.IsWaitingSpawn())
            RefreshControlRole();
        if (douseTarget == null) return;
        if (!Player.IsAlive() || MeetingHud.Instance != null || ExileController.Instance != null || SHRAntiBlackout.Active
            || douseTarget.IsDead() || douseTarget.Data.Disconnected || DouseTarget() != douseTarget)
        {
            douseTarget = null;
            readyAt = Time.unscaledTime;
            if (Player.IsAlive()) SHRKillRequests.SetRemainingCooldown(Player.Player, 0f);
            return;
        }
        if (Time.unscaledTime < douseEnds) return;
        ArsonistAbility.RpcDousePlayer(Player.GetAbility<ArsonistAbility>(), douseTarget);
        douseTarget = null;
        readyAt = Time.unscaledTime + Cooldown;
        SHRKillRequests.SetRemainingCooldown(Player.Player, Remaining);
        SHRRoleNameDisplay.Refresh();
    }

    private ExPlayerControl DouseTarget() => TargetCustomButtonBase.SetTarget(onlyCrewmates: false, targetingPlayer: Player.Player,
        isTargetable: target => Player.GetAbility<ArsonistAbility>()?.IsDousedSHR(target) == false);

    private void Ignite()
    {
        if (Player.GetAbility<ArsonistAbility>()?.CanIgniteSHR == true) ArsonistAbility.RpcIgniteAndWin(Player);
    }

    private bool StartDousing(ExPlayerControl target)
    {
        var arsonist = Player.GetAbility<ArsonistAbility>();
        if (arsonist == null) return false;
        douseTarget = target;
        if (douseTarget == null) return false;
        douseEnds = Time.unscaledTime + Arsonist.ArsonistDouseDuration;
        return true;
    }

    internal string Status => Player.GetAbility<PartTimerAbility>() is { } part
        ? part.Employer is { } employer ? " [" + SHRCamouflagerController.OriginalName(employer.Player) + "]"
            : " (" + part.DeathTurnsRemaining + ")"
        : Player.GetAbility<ArsonistAbility>() is { } arsonist ? " " + arsonist.SHRStatus
            + (douseTarget != null ? " (" + Mathf.CeilToInt(Remaining) + ")" : "")
        : Player.GetAbility<CreateLoversAbility>() is { Created: false, _enabledTimeLimit: true } lovers
            ? " (" + Mathf.CeilToInt(lovers.TimeRemaining) + ")" : "";
}
