using System;
using System.Collections.Generic;
using SuperNewRoles.Events;
using SuperNewRoles.Modules;
using SuperNewRoles.Mode;
using SuperNewRoles.Roles.Ability.CustomButton;
using SuperNewRoles.Roles.Modifiers;
using SuperNewRoles.Roles.Neutral;
using UnityEngine;

namespace SuperNewRoles.Roles.Ability;

public class CreateLoversAbility : TargetCustomButtonBase
{
    public float CoolTime { get; }
    public string _buttonText { get; }
    public Sprite _sprite { get; }
    public bool _isLoversMe { get; }
    public Action<List<ExPlayerControl>> _callback { get; }
    public override float DefaultTimer => CoolTime;

    public override string buttonText => _buttonText;

    public override Sprite Sprite => _sprite;

    protected override KeyType keytype => KeyType.Ability1;

    public ExPlayerControl CurrentTarget { get; private set; }

    public override Color32 OutlineColor => Lovers.Instance.RoleColor;

    public bool _enabledTimeLimit { get; }
    public float _timeLimit { get; }

    private bool _created = false;
    internal bool Created => _created;
    internal float TimeRemaining => Math.Max(0f, _timeLimit - _currentTimer);
    internal bool CanTargetSHR(ExPlayerControl target) => IsLoversTargetable(target) && !ShouldIgnoreTarget(target);
    public override bool OnlyCrewmates => false;
    private float _currentTimer = 0f;
    public override Func<ExPlayerControl, bool> IsTargetable => IsLoversTargetable;
    public override ShowTextType showTextType => _enabledTimeLimit ? ShowTextType.Show : ShowTextType.Hidden;
    public override string showText => _enabledTimeLimit ? ModTranslation.GetString("DurationTimerText", (int)(_timeLimit - _currentTimer) + 1) : string.Empty;

    public LoversCouple CreatedCouple { get; private set; }

    public CreateLoversAbility(float coolTime, string buttonText, Sprite sprite, bool IsLoversMe, Action<List<ExPlayerControl>> callback = null, bool enabledTimeLimit = false, float timeLimit = 0f)
    {
        CoolTime = coolTime;
        _buttonText = buttonText;
        _sprite = sprite;
        _isLoversMe = IsLoversMe;
        _callback = callback;
        _enabledTimeLimit = enabledTimeLimit;
        _timeLimit = timeLimit;
    }

    public override bool CheckIsAvailable()
    {
        return Player.IsAlive() && Player.Player.CanMove && Target != null;
    }

    public override bool CheckHasButton()
    {
        return base.CheckHasButton() && !_created;
    }

    public override void AttachToAlls()
    {
        base.AttachToAlls();
        if (_isLoversMe)
            CurrentTarget = Player;
        else
            CurrentTarget = null;
        if (ModeManager.IsMode(ModeId.SuperHostRoles) && AmongUsClient.Instance?.AmHost == true && !Player.AmOwner)
            SubscribeWithAbility(FixedUpdateEvent.Instance, OnFixedUpdate);
    }

    private bool IsLoversTargetable(ExPlayerControl player)
    {
        return CurrentTarget != player;
    }

    private bool ShouldIgnoreTarget(ExPlayerControl player)
    {
        if (player == null || player.IsLovers()) return true;
        if (player.HasAbility<CreateLoversAbility>() && (!_isLoversMe || player != Player)) return true;
        if (player.HasAbility<LoversBreakerAbility>()) return true;
        return false;
    }

    protected override bool ShouldCancelClickForTargetCore()
    {
        return ShouldIgnoreTarget(Target);
    }

    public override void AttachToLocalPlayer()
    {
        base.AttachToLocalPlayer();
        SubscribeWithAbility(FixedUpdateEvent.Instance, OnFixedUpdate);
    }
    private void OnFixedUpdate()
    {
        if (Player.IsDead() || Player.Data.Disconnected) return;
        if (!_enabledTimeLimit || _created) return;
        bool shr = ModeManager.IsMode(ModeId.SuperHostRoles);
        if (shr ? !SHRGameLifecycle.CanTickPlayerTimer(Player.Player)
            : HudManager.Instance?.IsIntroDisplayed != false || MeetingHud.Instance != null || ExileController.Instance != null)
            return;
        _currentTimer += Time.fixedDeltaTime;
        if (_currentTimer >= _timeLimit)
        {
            if (!ModeManager.IsMode(ModeId.SuperHostRoles) || AmongUsClient.Instance?.AmHost == true)
                Player.RpcCustomDeath(CustomDeathType.Suicide);
        }
    }

    public override void OnClick()
    {
        if (_created) return;
        if (ShouldIgnoreTarget(Target))
            return;
        if (CurrentTarget == null || CurrentTarget.IsDead() || ShouldIgnoreTarget(CurrentTarget))
        {
            CurrentTarget = Target;
            NameText.UpdateNameInfo(CurrentTarget);
        }
        else
        {
            RpcCustomCreateLovers(CurrentTarget, Target);
            _callback?.Invoke([CurrentTarget, Target]);
        }
    }

    internal bool TryUseSHR(ExPlayerControl target = null)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles) || !Player.IsAlive() || _created) return false;
        target ??= SetTarget(onlyCrewmates: false, targetingPlayer: Player.Player,
            isTargetable: CanTargetSHR);
        if (target == null) return false;
        Target = target;
        OnClick();
        return true;
    }
    [CustomRPC]
    public void RpcCustomCreateLovers(ExPlayerControl playerA, ExPlayerControl playerB)
    {
        if (_created) return;
        CreatedCouple = AssignRoles.CustomSetLovers(playerA, playerB, AssignRoles.LoversIndex, true);
        // キューピッド能力にも作成したラバーズの情報を同期しておく
        if (Player.TryGetAbility<CupidAbility>(out var cupidAbility))
        {
            cupidAbility.SetLovers(playerA.PlayerId, playerB.PlayerId);
        }
        _created = true;
        NameText.UpdateAllNameInfo();
    }
}
