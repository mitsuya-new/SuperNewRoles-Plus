using System;
using AmongUs.GameOptions;
using SuperNewRoles.Events;
using SuperNewRoles.Events.PCEvents;
using SuperNewRoles.Modules;
using SuperNewRoles.Mode;
using SuperNewRoles.Patches;
using SuperNewRoles.Roles.Ability.CustomButton;
using SuperNewRoles.Roles.Neutral;
using TMPro;
using UnityEngine;

namespace SuperNewRoles.Roles.Ability;

public record SchrodingersCatData(
    bool HasKillAbility,
    float KillCooldown,
    bool ObservedImpostorVision,
    bool ObservedCanVent,
    bool KillVictimSuicide,
    float SuicideTime,
    bool BeCrewOnExile,
    bool CrewOnKillByNonSpecific
);

public enum SchrodingersCatTeam
{
    SchrodingersCat,
    Crewmate,
    Madmate,
    Impostor,
    Friends,
    Jackal,
    Pavlovs,
    PavlovFriends,
}

public class SchrodingersCatAbility : AbilityBase
{
    private readonly SchrodingersCatData _data;
    internal bool IsSHRTeammate(ExPlayerControl player) => GetFaction(player) == Faction(CurrentTeam);
    internal Color SHRTeamColor => Faction(CurrentTeam) switch
    {
        SchrodingersCatTeam.Impostor => Palette.ImpostorRed,
        SchrodingersCatTeam.Jackal => Jackal.Instance.RoleColor,
        SchrodingersCatTeam.Pavlovs => PavlovsOwner.Instance.RoleColor,
        SchrodingersCatTeam.Crewmate => Palette.CrewmateBlue,
        _ => SchrodingersCat.Instance.RoleColor,
    };
    public SchrodingersCatTeam CurrentTeam { get; private set; }
    private bool HasObservedKill => CurrentTeam is SchrodingersCatTeam.Impostor or SchrodingersCatTeam.Jackal or SchrodingersCatTeam.Pavlovs;

    internal const float MaxMeleeKillSnapDistance = 3.5f;
    internal static bool ShouldSnapKillerToTarget(Vector2 killerPos, Vector2 targetPos)
        => ShouldSnapKillerToTarget(killerPos.x, killerPos.y, targetPos.x, targetPos.y);
    internal static bool ShouldSnapKillerToTarget(float killerX, float killerY, float targetX, float targetY)
        => ModHelpers.IsPositionDistance(killerX, killerY, targetX, targetY, MaxMeleeKillSnapDistance);

    public SchrodingersCatAbility(SchrodingersCatData data)
    {
        _data = data;
    }

    public override void AttachToAlls()
    {
        var parent = new AbilityParentAbility(this);
        Player.AttachAbility(new CustomVentAbility(() => HasObservedKill && _data.ObservedCanVent, priority: AbilityPriority.RuntimeOverride), parent);
        Player.AttachAbility(new ImpostorVisionAbility(() => HasObservedKill && _data.ObservedImpostorVision, AbilityPriority.RuntimeOverride), parent);
        Player.AttachAbility(new CustomSaboAbility(() => CurrentTeam == SchrodingersCatTeam.Impostor), parent);

        if (HasObservedKill)
            AttachKillButton(parent);

        SubscribeWithAbility(NameTextUpdateEvent.Instance, OnNameTextUpdate);
        SubscribeWithAbility(WrapUpEvent.Instance, OnWrapUp);
        SubscribeWithAbility(FinalizeTryKillEvent.Instance, OnFinalizeTryKill);
    }

    private void OnFinalizeTryKill(TryKillEventData data)
    {
        if (ModeManager.IsMode(ModeId.SuperHostRoles) && AmongUsClient.Instance?.AmHost != true) return;
        if (data.RefSuccess && data.RefTarget == Player && data.RefTarget?.Player != null &&
            !data.RefTarget.Player.protectedByGuardianThisRound &&
            TryObserve(data.Killer, data.RefTarget, inMeeting: false, out _))
            data.RefSuccess = false;
    }

    private void AttachKillButton(AbilityParentAbility parent)
    {
        Player.AttachAbility(new CustomKillButtonAbility(
            () => HasObservedKill,
            () => _data.KillCooldown,
            () => false,
            isTargetable: player => player.IsAlive() && GetFaction(player) != Faction(CurrentTeam)), parent);
    }

    private void OnWrapUp(WrapUpEventData data)
    {
        if (_data.BeCrewOnExile && data.exiled?.PlayerId == Player.PlayerId && CurrentTeam == SchrodingersCatTeam.SchrodingersCat)
            Join(SchrodingersCatTeam.Crewmate);
    }

    private void Join(SchrodingersCatTeam team)
    {
        if (ModeManager.IsMode(ModeId.SuperHostRoles) && AmongUsClient.Instance?.AmHost == true)
            RpcSetSHRTeam(this, team);
        else ApplyJoinedTeam(team);
    }

    private void ApplyJoinedTeam(SchrodingersCatTeam team)
    {
        if (CurrentTeam == team) return;
        CurrentTeam = team;
        if (HasObservedKill)
            AttachKillButton(new AbilityParentAbility(this));
        NameText.UpdateAllNameInfo();
    }

    [CustomRPC]
    public static void RpcSetSHRTeam(SchrodingersCatAbility ability, SchrodingersCatTeam team)
    {
        if (ability == null) return;
        SHRSpawnPositionGuard.Capture(ability.Player, "cat team change");
        ability.ApplyJoinedTeam(team);
        if (ability.Player.IsAlive()) RoleManager.Instance.SetRole(ability.Player.Player,
            team == SchrodingersCatTeam.Impostor ? RoleTypes.Impostor : RoleTypes.Crewmate);
        SHRRoleAssignment.RefreshChangedRole(ability.Player);
        if (AmongUsClient.Instance?.AmHost == true && ability.Player.GetAbility<CustomKillButtonAbility>() is { } kill)
            SHRKillRequests.SetRemainingCooldown(ability.Player.Player, kill.DefaultTimer);
        SHRRoleNameDisplay.Refresh();
    }

    internal static bool TryObserve(ExPlayerControl killer, ExPlayerControl target, bool inMeeting, out bool killerDies)
    {
        killerDies = false;
        if (ModeManager.IsMode(ModeId.SuperHostRoles) && AmongUsClient.Instance?.AmHost != true) return false;
        if (killer == null || target == null || killer == target || !target.IsAlive())
            return false;
        var ability = target.GetAbility<SchrodingersCatAbility>();
        if (ability == null || ability.CurrentTeam != SchrodingersCatTeam.SchrodingersCat)
            return false;
        return ability.Observe(killer, inMeeting, out killerDies);
    }

    private bool Observe(ExPlayerControl killer, bool inMeeting, out bool killerDies)
    {
        killerDies = false;
        var faction = GetFaction(killer);
        if (faction == SchrodingersCatTeam.SchrodingersCat)
        {
            if (_data.CrewOnKillByNonSpecific)
                Join(SchrodingersCatTeam.Crewmate);
            return false;
        }

        Join(_data.HasKillAbility ? faction : faction switch
        {
            SchrodingersCatTeam.Impostor => SchrodingersCatTeam.Madmate,
            SchrodingersCatTeam.Jackal => SchrodingersCatTeam.Friends,
            SchrodingersCatTeam.Pavlovs => SchrodingersCatTeam.PavlovFriends,
            _ => faction
        });

        if (ShouldTriggerObservationSuicide(HasObservedKill, _data.KillVictimSuicide, faction,
            killer.IsJackalTeam(), killer.IsPavlovsDog()))
        {
            if (inMeeting)
                killerDies = true;
            else if (_data.SuicideTime <= 0)
                killer.CatObservationSuicide();
            else
            {
                CatObservationSuicideAbility.Schedule(killer, _data.SuicideTime);
            }
        }

        if (!inMeeting && !killer.IsDead() && killer.AmOwner &&
            ShouldSnapKillerToTarget(killer.GetTruePosition(), Player.GetTruePosition()))
            killer.Player.NetTransform.RpcSnapTo(Player.Player.transform.position);
        if (!inMeeting && ModeManager.IsMode(ModeId.SuperHostRoles) && AmongUsClient.Instance?.AmHost == true)
        {
            SHRKillRequests.SetRemainingCooldown(killer.Player, SHRPlayerOptions.KillCooldown(killer), protectedTarget: Player.Player);
            RpcSHRGuardEffect(this, killer);
        }
        if (!ModeManager.IsMode(ModeId.SuperHostRoles) && Player.AmOwner && HudManager.Instance != null)
        {
            if (!inMeeting)
                Player.MyPhysics.body.velocity = Vector2.zero;
            HudManager.Instance.KillOverlay.ShowKillAnimation(killer.Data, Player.Data);
        }
        return true;
    }

    [CustomRPC]
    public static void RpcSHRGuardEffect(SchrodingersCatAbility ability, ExPlayerControl killer)
    {
        if (ability?.Player?.AmOwner != true || killer?.Data == null || !ability.Player.IsAlive()) return;
        ability.Player.MyPhysics.body.velocity = Vector2.zero;
        DestroyableSingleton<HudManager>.Instance.KillOverlay.ShowKillAnimation(killer.Data, ability.Player.Data);
    }

    internal static bool ShouldTriggerObservationSuicide(bool catHasKill, bool suicideEnabled,
        SchrodingersCatTeam killerFaction, bool killerIsJackalOrSidekick, bool killerIsPavlovsDog)
        => catHasKill && suicideEnabled && (killerFaction switch
        {
            SchrodingersCatTeam.Impostor => true,
            SchrodingersCatTeam.Jackal => killerIsJackalOrSidekick,
            SchrodingersCatTeam.Pavlovs => killerIsPavlovsDog,
            _ => false
        });

    private static SchrodingersCatTeam GetFaction(ExPlayerControl player)
    {
        if (player.GetAbility<SchrodingersCatAbility>() is { } cat)
            return Faction(cat.CurrentTeam);
        if (player.IsJackalTeamWins())
            return SchrodingersCatTeam.Jackal;
        if (player.IsPavlovsTeam())
            return SchrodingersCatTeam.Pavlovs;
        if (player.IsMadRoles() || player.roleBase?.AssignedTeam == AssignedTeamType.Impostor ||
            (player.roleBase == null && player.IsImpostor()))
            return SchrodingersCatTeam.Impostor;
        return player.IsCrewmate() ? SchrodingersCatTeam.Crewmate : SchrodingersCatTeam.SchrodingersCat;
    }

    private static SchrodingersCatTeam Faction(SchrodingersCatTeam team) => team switch
    {
        SchrodingersCatTeam.Madmate => SchrodingersCatTeam.Impostor,
        SchrodingersCatTeam.Friends => SchrodingersCatTeam.Jackal,
        SchrodingersCatTeam.PavlovFriends => SchrodingersCatTeam.Pavlovs,
        _ => team
    };

    internal static SchrodingersCatTeam? GetWinningFaction(GameOverReason reason) => reason switch
        {
            GameOverReason.CrewmatesByTask or GameOverReason.CrewmatesByVote => SchrodingersCatTeam.Crewmate,
            GameOverReason.ImpostorsByKill or GameOverReason.ImpostorsByVote or GameOverReason.ImpostorsBySabotage
                or (GameOverReason)CustomGameOverReason.TaskerWin => SchrodingersCatTeam.Impostor,
            (GameOverReason)CustomGameOverReason.JackalWin => SchrodingersCatTeam.Jackal,
            (GameOverReason)CustomGameOverReason.PavlovsWin => SchrodingersCatTeam.Pavlovs,
            _ => null
        };

    internal bool WinsWith(SchrodingersCatTeam winningFaction) => Faction(CurrentTeam) == winningFaction;

    private void OnNameTextUpdate(NameTextUpdateEventData data)
    {
        var faction = Faction(CurrentTeam);
        if (faction == SchrodingersCatTeam.SchrodingersCat) return;
        var viewer = ExPlayerControl.LocalPlayer;
        if (data.Player == Player)
        {
            if (faction == SchrodingersCatTeam.Crewmate)
            {
                NameText.SetNameTextColor(Player, Color.white, true);
                return;
            }
            if (!data.Visible && !CanViewerRecognize(viewer, faction)) return;
        }
        else if (!Player.AmOwner || faction == SchrodingersCatTeam.Crewmate || GetFaction(data.Player) != faction)
        {
            return;
        }

        Color32 color = faction switch
        {
            SchrodingersCatTeam.Impostor => Palette.ImpostorRed,
            SchrodingersCatTeam.Jackal => Jackal.Instance.RoleColor,
            _ => PavlovsDog.Instance.RoleColor
        };
        NameText.SetNameTextColor(data.Player, color, true);
    }

    private static bool CanViewerRecognize(ExPlayerControl viewer, SchrodingersCatTeam faction)
    {
        if (viewer == null || GetFaction(viewer) != faction) return false;
        if (viewer.GetAbility<SchrodingersCatAbility>() != null) return true;
        return faction switch
        {
            SchrodingersCatTeam.Impostor => viewer.IsImpostor() ||
                (viewer.roleBase?.AssignedTeam == AssignedTeamType.Impostor && !viewer.IsMadRoles()) ||
                viewer.GetAbility<KnowImpostorAbility>()?.CanKnowImpostors() == true,
            SchrodingersCatTeam.Jackal => viewer.IsJackalTeam() ||
                viewer.GetAbility<JFriendAbility>()?.CanKnowJackal() == true,
            _ => true
        };
    }
}

public sealed class CatObservationSuicideAbility : AbilityBase
{
    internal bool Pending => _suicideTarget != null;
    private ExPlayerControl _suicideTarget;
    private float _suicideDeadline;
    private TextMeshPro _suicideText;

    internal static void Schedule(ExPlayerControl killer, float delay)
    {
        var timer = killer.GetAbility<CatObservationSuicideAbility>();
        if (timer == null)
        {
            timer = new CatObservationSuicideAbility();
            killer.AttachAbility(timer, new AbilityParentPlayer(killer));
        }

        float deadline = Time.time + delay;
        if (timer._suicideTarget == null || deadline < timer._suicideDeadline)
        {
            timer._suicideTarget = killer;
            timer._suicideDeadline = deadline;
        }
    }

    public override void AttachToAlls()
    {
        SubscribeWithAbility(PreCalledMeetingEvent.Instance, OnPreCalledMeeting);
        SubscribeWithAbility(FixedUpdateEvent.Instance, OnFixedUpdate);
    }

    public override void DetachToAlls() => ClearSuicideText();

    private void OnPreCalledMeeting(CalledMeetingEventData data)
    {
        if (_suicideTarget != null)
            ResolveSuicide();
    }

    private void OnFixedUpdate()
    {
        if (_suicideTarget == null) return;
        if (_suicideTarget.IsDead())
        {
            _suicideTarget = null;
            ClearSuicideText();
            return;
        }

        float remaining = Mathf.Max(0, _suicideDeadline - Time.time);
        if (remaining <= 0 && AmongUsClient.Instance.AmHost)
        {
            if (ModeManager.IsMode(ModeId.SuperHostRoles)) ResolveSuicide();
            else RpcResolveSuicide();
            return;
        }

        if (!_suicideTarget.AmOwner || HudManager.Instance?.roomTracker == null) return;
        if (_suicideText == null)
        {
            var tracker = HudManager.Instance.roomTracker;
            _suicideText = GameObject.Instantiate(tracker.text, tracker.transform);
            _suicideText.transform.localPosition = new Vector3(0, 0.4f, 0);
            _suicideText.alignment = TextAlignmentOptions.Center;
            _suicideText.color = SchrodingersCat.Instance.RoleColor;
        }
        _suicideText.gameObject.SetActive(true);
        _suicideText.text = ModTranslation.GetString("SchrodingersCatSuicideText") + $" {Mathf.CeilToInt(remaining)}s";
    }

    [CustomRPC]
    private void RpcResolveSuicide() => ResolveSuicide();

    private void ResolveSuicide()
    {
        var target = _suicideTarget;
        _suicideTarget = null;
        ClearSuicideText();
        if (target != null && target.IsAlive())
            target.CatObservationSuicide();
    }

    private void ClearSuicideText()
    {
        if (_suicideText != null)
            GameObject.Destroy(_suicideText.gameObject);
        _suicideText = null;
    }
}
