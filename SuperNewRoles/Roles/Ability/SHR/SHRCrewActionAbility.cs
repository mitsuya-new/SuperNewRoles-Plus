using System;
using AmongUs.GameOptions;
using InnerNet;
using SuperNewRoles.CustomOptions.Categories;
using SuperNewRoles.Events;
using SuperNewRoles.Events.PCEvents;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.Crewmate;
using SuperNewRoles.Roles.Impostor;
using SuperNewRoles.Roles.CrewMate;
using UnityEngine;

namespace SuperNewRoles.Mode;

internal sealed class SHRCrewActionTimer
{
    private float readyAt;
    private float? pendingAt;
    internal bool Pending => pendingAt.HasValue;
    internal float Remaining(float now) => Math.Max(0f, (pendingAt ?? readyAt) - now);
    internal void Reset(float now, float cooldown) { pendingAt = null; readyAt = now + cooldown; }
    internal bool Queue(float now, float delay)
    {
        if (Pending || now < readyAt) return false;
        pendingAt = now + Math.Max(0f, delay);
        return true;
    }
    internal bool Consume(float now, float cooldown)
    {
        if (!pendingAt.HasValue || now < pendingAt.Value) return false;
        Reset(now, cooldown);
        return true;
    }
}

public sealed class SHRCrewActionAbility : AbilityBase
{
    private readonly SHRCrewActionTimer timer = new();
    private Vector2? storedPosition;
    private float positionNoticeUntil;
    private bool initialized;
    private bool ventQueued;
    private float ventReadyAt;
    private float nextInputAt;
    private int generation;
    internal static bool Supports(RoleId role) => role is RoleId.Moving or RoleId.NiceTeleporter or RoleId.Doorr or RoleId.Santa or RoleId.Nun or RoleId.Pteranodon or RoleId.Worshiper or RoleId.BlackSanta;
    internal static bool UsesGiftKill(RoleId role) => role is RoleId.Santa or RoleId.BlackSanta;
    internal static bool UsesEngineer(RoleId role) => role is RoleId.Moving or RoleId.NiceTeleporter or RoleId.Pteranodon;
    internal static SHRAbilityTrigger TriggerFor(RoleId role) => UsesGiftKill(role) ? 0 : UsesEngineer(role) || role == RoleId.Worshiper
        ? SHRAbilityTrigger.Pet : SHRAbilityTrigger.Phantom;
    internal float Remaining => ventQueued ? Math.Max(0f, ventReadyAt - Time.unscaledTime) : timer.Remaining(Time.unscaledTime);
    private float Cooldown => Player.Role switch
    {
        RoleId.Moving => Moving.MovingCooldown,
        RoleId.NiceTeleporter => NiceTeleporter.NiceTeleporterCooldown,
        RoleId.Santa => Santa.SantaAbilityCooldown,
        RoleId.BlackSanta => SuperNewRoles.Roles.Madmates.BlackSanta.BlackSantaAbilityCooldown,
        RoleId.Worshiper => SuperNewRoles.Roles.Madmates.Worshiper.WorshiperAbilitySuicideCoolTime,
        RoleId.Nun => Nun.NunCoolTime,
        RoleId.Pteranodon => Pteranodon.PteranodonCoolTime,
        _ => Doorr.DoorrCoolTime,
    };

    internal static void AttachIfSupported(ExPlayerControl player)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || !SHRPlayerOptions.IsVanillaGuest(player.Player) || !Supports(player.Role)
            || player.GetAbility<SHRCrewActionAbility>() != null) return;
        player.AttachAbility(new SHRCrewActionAbility(), new AbilityParentRole(player, player.roleBase));
    }

    public override void AttachToAlls()
    {
        if (!UsesGiftKill(Player.Role))
            Player.AttachAbility(new SHRAbilityTriggerAbility(TriggerFor(Player.Role),
                _ => Activate(), CanUse), new AbilityParentAbility(this));
        SubscribeWithAbility(FixedUpdateEvent.Instance, Tick);
        SubscribeWithAbility(PreCalledMeetingEvent.Instance, _ => Reset());
        SubscribeWithAbility(WrapUpEvent.Instance, _ => Reset());
    }

    private bool CanUse() => initialized && Player.IsAlive() && !ventQueued && !timer.Pending && Remaining <= 0f
        && Time.unscaledTime >= nextInputAt && (Player.Role != RoleId.Doorr || Player.GetAbility<DoorrAbility>()?.CanUseSHR == true)
        && (Player.Role is not (RoleId.Santa or RoleId.BlackSanta) || Player.GetAbility<SantaAbility>()?.FindTargetSHR() != null);

    internal static float CooldownAfterReset(RoleId role, float cooldown, InitialCooldownType setting, bool starting)
        => role == RoleId.Nun && !starting ? cooldown : SHRKillRequests.InitialCooldown(cooldown, setting);

    private void Reset(bool starting = false)
    {
        generation++;
        ventQueued = false;
        timer.Reset(Time.unscaledTime, CooldownAfterReset(Player.Role, Cooldown, GameSettingOptions.InitialCooldown, starting));
        Send();
    }

    private void Send()
    {
        if (UsesGiftKill(Player.Role)) SHRKillRequests.SetRemainingCooldown(Player.Player, Remaining);
        else SHRPlayerOptions.Send(Player.Player, abilityCooldown: Remaining, resetAbility: Player.IsAlive());
    }

    internal bool TryGiveFromKill(ExPlayerControl target)
    {
        if (!UsesGiftKill(Player.Role) || !initialized || Remaining > 0f || CoreGiftUnavailable(target)) return false;
        Vector2 delta = target.GetTruePosition() - Player.GetTruePosition();
        if (delta.magnitude > GameManager.Instance.LogicOptions.GetKillDistance() + 0.5f
            || PhysicsHelpers.AnyNonTriggersBetween(Player.GetTruePosition(), delta.normalized, delta.magnitude, Constants.ShipAndObjectsMask)) return false;
        if (Player.GetAbility<SantaAbility>()?.TryGiveSHR(target) != true) return false;
        timer.Reset(Time.unscaledTime, Cooldown);
        Send();
        SHRRoleNameDisplay.Refresh();
        return true;
    }

    private bool CoreGiftUnavailable(ExPlayerControl target)
        => !SHRAbilityTriggerPatches.CanActivate(Player.Player) || target?.Data == null || target == Player
            || target.IsDead() || target.Data.Disconnected || target.Player.inVent || target.Player.onLadder || target.Player.inMovingPlat;

    internal void Activate()
    {
        if (!CanUse()) return;
        nextInputAt = Time.unscaledTime + 0.35f;
        if (Player.Role == RoleId.Pteranodon)
        {
            if (Player.GetAbility<PteranodonAbility>()?.TryStartSHR() != true) return;
            timer.Reset(Time.unscaledTime, Cooldown);
        }
        else if (Player.Role == RoleId.Nun)
        {
            if (Player.GetAbility<NunAbility>()?.TryUseSHR() != true) return;
            timer.Reset(Time.unscaledTime, Cooldown);
        }
        else if (Player.Role == RoleId.Worshiper)
        {
            timer.Reset(Time.unscaledTime, Cooldown);
            SHRMurderSync.Murder(Player, Player, finalStatus: FinalStatus.Suicide);
        }
        else if (Player.Role is RoleId.Santa or RoleId.BlackSanta)
        {
            var santa = Player.GetAbility<SantaAbility>();
            if (santa?.TryGiveSHR(santa.FindTargetSHR()) != true) return;
            timer.Reset(Time.unscaledTime, Cooldown);
        }
        else if (Player.Role == RoleId.NiceTeleporter)
        {
            if (NiceTeleporter.NiceTeleporterWaitingTime > 0f)
                Player.GetAbility<TeleporterAbility>()?.RpcShowTeleportWaitingEffect(Player, NiceTeleporter.NiceTeleporterWaitingTime);
            timer.Queue(Time.unscaledTime, NiceTeleporter.NiceTeleporterWaitingTime);
            CompleteTeleport();
        }
        else if (Player.Role == RoleId.Moving)
        {
            if (!storedPosition.HasValue)
            {
                storedPosition = Player.transform.position;
                positionNoticeUntil = Time.unscaledTime + 2f;
            }
            else
            {
                if (!SHRVanillaRpcRouter.Teleport(Player, storedPosition.Value)) return;
                storedPosition = null;
            }
            timer.Reset(Time.unscaledTime, Cooldown);
        }
        else
        {
            if (Player.GetAbility<DoorrAbility>()?.TryUseSHR() != true) return;
            timer.Reset(Time.unscaledTime, Cooldown);
        }
        Send();
        SHRRoleNameDisplay.Refresh();
    }

    private void CompleteTeleport()
    {
        if (!timer.Consume(Time.unscaledTime, Cooldown)) return;
        Player.GetAbility<TeleporterAbility>()?.TryTeleportSHR();
        Send();
    }

    internal void ActivateFromVent()
    {
        if (!CanUse()) return;
        ventQueued = true;
        ventReadyAt = Time.unscaledTime + 0.9f;
        int current = generation;
        int gameId = AmongUsClient.Instance.GameId;
        Send();
        new LateTask(() =>
        {
            if (current != generation || AmongUsClient.Instance?.GameId != gameId
                || Player.GetAbility<SHRCrewActionAbility>() != this) return;
            ventQueued = false;
            if (SHRAbilityTriggerPatches.CanActivate(Player.Player)) Activate();
        }, 0.9f, "SHR crew action after vent exit");
    }

    private void Tick()
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started || AmongUsClient.Instance.IsGameOver
            || Player?.Data == null || Player.Data.Disconnected || !SHRGameLifecycle.IsReady) return;
        if (!initialized) { initialized = true; Reset(starting: true); }
        if (Player.IsDead() || MeetingHud.Instance != null || ExileController.Instance != null)
        {
            if (timer.Pending || ventQueued) Reset();
            return;
        }
        if (timer.Pending && timer.Remaining(Time.unscaledTime) <= 0f)
        {
            if (SHRAbilityTriggerPatches.CanActivate(Player.Player)) CompleteTeleport();
            else { timer.Reset(Time.unscaledTime, Cooldown); Send(); }
        }
    }

    public override void DetachToAlls() { generation++; ventQueued = false; }
    internal string Status => Player.Role switch
    {
        RoleId.Moving when storedPosition.HasValue && MeetingHud.Instance == null && Time.unscaledTime < positionNoticeUntil
            => "\n" + ModTranslation.GetString("MovingPositionSetText"),
        RoleId.Moving when storedPosition.HasValue => " [" + ModTranslation.GetString("MovingPositionSetText") + "]",
        RoleId.BlackSanta when Remaining > 0f => $" ({Mathf.CeilToInt(Remaining)}s)",
        RoleId.Worshiper when Remaining > 0f => $" ({Mathf.CeilToInt(Remaining)}s)",
        _ => "",
    };
}
