using System;
using System.Collections.Generic;
using SuperNewRoles.CustomOptions;
using SuperNewRoles.Events;
using SuperNewRoles.Modules;
using SuperNewRoles.Modules.Events;
using SuperNewRoles.Mode;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.Ability.CustomButton;
using SuperNewRoles.WaveCannonObj;
using UnityEngine;

namespace SuperNewRoles.Roles.Neutral;

class Bullet : RoleBase<Bullet>
{
    public override RoleId Role { get; } = RoleId.Bullet;
    public override Color32 RoleColor { get; } = Jackal.Instance.RoleColor;
    public override List<Func<AbilityBase>> Abilities { get; } = [
        () => new JSidekickAbility(canUseVent: WaveCannonJackal.WaveCannonJackalCanUseVent),
        () => new BulletAbility(WaveCannonJackal.WaveCannonJackalBulletLoadBulletCooltime, WaveCannonJackal.WaveCannonJackalBulletLoadedChargeTime),
        () => BulletAbility.CreatePositionArrows()
    ];

    public override QuoteMod QuoteMod { get; } = QuoteMod.SuperNewRoles;

    public override AssignedTeamType AssignedTeam { get; } = AssignedTeamType.Neutral;

    public override WinnerTeamType WinnerTeam { get; } = WinnerTeamType.Neutral;

    public override TeamTag TeamTag { get; } = TeamTag.Neutral;

    public override RoleTag[] RoleTags { get; } = [];

    public override short IntroNum { get; } = 1;

    public override RoleOptionMenuType OptionTeam { get; } = RoleOptionMenuType.Hidden;
}

public class BulletAbility : TargetCustomButtonBase
{
    public float CoolDown { get; }
    public float EffectDuration { get; }

    public override Color32 OutlineColor => Bullet.Instance.RoleColor;

    public override bool OnlyCrewmates => false;

    public override float DefaultTimer => CoolDown;

    public override string buttonText => ModTranslation.GetString("BulletButton");


    public override Sprite Sprite => AssetManager.GetAsset<Sprite>("BulletLoadBulletButton.png");

    protected override KeyType keytype => KeyType.Ability1;
    public override Func<ExPlayerControl, bool> IsTargetable => (player) => player == ParentPlayer;

    // 親の情報は弾の役職付与後に登録され、役職交換時にも移動する。
    private ExPlayerControl ParentPlayer
    {
        get
        {
            var parent = Player?.GetAbility<PromoteOnParentDeathAbility>()?.Owner?.Player;
            return parent?.Player != null && ExPlayerControl.ById(parent.PlayerId) == parent &&
                parent != Player && parent.Role == RoleId.WaveCannonJackal
                ? parent : null;
        }
    }
    private WaveCannonAbility _loadedCannon;
    private WaveCannonAbility _waveCannonAbility => ParentPlayer?.GetAbility<WaveCannonAbility>();
    private float shrReadyAt;
    internal float SHRRemaining => Mathf.Max(0f, shrReadyAt - Time.unscaledTime);
    internal ExPlayerControl SHRParent => ParentPlayer;
    internal bool SHRLoaded => _waveCannonAbility?.bullet == Player;
    internal bool SHRBlocksEmergency => _waveCannonAbility?.WaveCannonObject is WaveCannonObjectBullet;
    internal string SHRStatus => SHRLoaded ? " ☆" : SHRRemaining > 0f ? $" ({Mathf.CeilToInt(SHRRemaining)}s)" : "";


    public BulletAbility(float coolDown, float effectDuration)
    {
        CoolDown = coolDown;
        EffectDuration = effectDuration;
    }
    public override void AttachToAlls()
    {
        base.AttachToAlls();
        SubscribeWithAbility(FixedUpdateEvent.Instance, UpdateParentLink);
        SubscribeWithAbility(PlayerPhysicsFixedUpdateEvent.Instance, OnPlayerPhysicsFixedUpdate);
        SubscribeWithAbility(NameTextUpdateEvent.Instance, OnNameTextUpdate);
        SubscribeWithAbility(MeetingStartEvent.Instance, OnMeetingStart);
        SubscribeWithAbility(EmergencyCheckEvent.Instance, OnEmergencyCheck);
        if (ModeManager.IsMode(ModeId.SuperHostRoles) && AmongUsClient.Instance?.AmHost == true)
        {
            shrReadyAt = Time.unscaledTime + CoolDown;
            SubscribeWithAbility(WrapUpEvent.Instance, _ => shrReadyAt = Time.unscaledTime + CoolDown);
            if (SHRPlayerOptions.IsVanillaGuest(Player.Player))
                Player.AttachAbility(new SHRAbilityTriggerAbility(SHRAbilityTrigger.Pet, _ => TryLoadSHR(), CanLoadSHR), new AbilityParentAbility(this));
        }
    }
    public override void DetachToAlls()
    {
        base.DetachToAlls();
        Unload();
    }
    private void OnNameTextUpdate(NameTextUpdateEventData data)
    {
        var parent = ParentPlayer;
        if (parent != null && ExPlayerControl.ById(Player.PlayerId) == Player &&
            (data.Player == Player || data.Player == parent))
        {
            if (Player.AmOwner || parent.AmOwner)
            {
                NameText.AddNameText(data.Player, ModHelpers.Cs(Bullet.Instance.RoleColor, "☆"), true);
            }
        }
    }

    private void UpdateParentLink()
    {
        if (_loadedCannon == null) return;
        var parent = ParentPlayer;
        if (parent == null || Player?.Player == null || parent.IsDead() || Player.IsDead() ||
            _loadedCannon.bullet != Player || parent.GetAbility<WaveCannonAbility>() != _loadedCannon)
            Unload();
    }

    internal static PlayerArrowsAbility CreatePositionArrows()
        => new PlayerArrowsAbility(GetPositionTargets, (_) => Jackal.Instance.RoleColor);

    private static IEnumerable<ExPlayerControl> GetPositionTargets()
    {
        var viewer = ExPlayerControl.LocalPlayer;
        if (viewer?.Player == null || viewer.IsDead() || Camera.main == null) yield break;

        if (viewer.Role == RoleId.Bullet && WaveCannonJackal.WaveCannonJackalBulletCanSeeParent)
        {
            var parent = viewer.GetAbility<BulletAbility>()?.ParentPlayer;
            if (parent != null && parent.IsAlive()) yield return parent;
            yield break;
        }

        if (viewer.Role != RoleId.WaveCannonJackal || !WaveCannonJackal.WaveCannonJackalCanSeeBullet) yield break;
        foreach (var bullet in ExPlayerControl.ExPlayerControls)
        {
            if (bullet?.Player != null && bullet.Role == RoleId.Bullet && bullet.IsAlive() &&
                bullet.GetAbility<BulletAbility>()?.ParentPlayer == viewer)
                yield return bullet;
        }
    }
    private void OnMeetingStart(MeetingStartEventData data) => Unload();

    private void Unload()
    {
        bool loaded = _loadedCannon != null;
        // 役職解除で親の情報が先に外れても、装填先を解放できるようにする。
        if (_loadedCannon != null && _loadedCannon.bullet == Player)
            _loadedCannon.bullet = null;
        _loadedCannon = null;
        if (loaded && ModeManager.IsMode(ModeId.SuperHostRoles) && Player.IsAlive())
        {
            if (Player.AmOwner) Player.Player.moveable = true;
            if (AmongUsClient.Instance?.AmHost == true) SHRPlayerOptions.Send(Player.Player);
        }
    }
    private void OnEmergencyCheck(EmergencyCheckEventData data)
    {
        if (ParentPlayer?.GetAbility<WaveCannonAbility>()?.WaveCannonObject is WaveCannonObjectBullet)
        {
            data.RefEmergencyTexts.Add(ModTranslation.GetString("BulletEmergencyText"));
            data.RefEnabledEmergency = false;
        }
    }
    private void OnPlayerPhysicsFixedUpdate(PlayerPhysicsFixedUpdateEventData data)
    {
        if (_loadedCannon == null || _loadedCannon.bullet != Player || data.Instance.myPlayer.PlayerId != Player.PlayerId) return;
        var parent = ParentPlayer;
        if (parent == null || parent.IsDead() || Player.IsDead() || parent.GetAbility<WaveCannonAbility>() != _loadedCannon) return;
        if (ModeManager.IsMode(ModeId.SuperHostRoles))
        {
            if (AmongUsClient.Instance?.AmHost != true) return;
            Player.NetTransform.RpcSnapTo(parent.transform.position);
        }
        Player.transform.position = parent.transform.position;
        Player.NetTransform.SnapTo(parent.transform.position);
        Player.MyPhysics.body.velocity = Vector2.zero;
    }

    private WaveCannonAbility GetLoadableCannon()
    {
        var parent = ParentPlayer;
        if (parent == null || parent.IsDead() || Player.IsDead()) return null;
        var cannon = parent.GetAbility<WaveCannonAbility>();
        // 生成済みの通常砲は超波動砲に切り替わらないため、消滅まで装填を禁止する。
        if (cannon == null || cannon.WaveCannonObject != null || cannon.Type == WaveCannonType.Bullet) return null;
        return cannon;
    }

    public override bool CheckIsAvailable()
    {
        return Target != null && Target == ParentPlayer && GetLoadableCannon() != null;
    }
    public override bool CheckHasButton()
    {
        return base.CheckHasButton() && GetLoadableCannon() != null;
    }

    public override void OnClick()
    {
        if (ModeManager.IsMode(ModeId.SuperHostRoles))
        {
            RpcRequestSHRLoad(this);
            return;
        }
        RpcBullet();
    }

    private bool CanLoadSHR() => SHRRemaining <= 0f && Player.IsAlive() && ParentPlayer?.IsAlive() == true
        && _waveCannonAbility != null && _waveCannonAbility.Type != WaveCannonType.Bullet
        && _waveCannonAbility.SHRController?.Busy != true
        && TargetCustomButtonBase.SetTarget(targetingPlayer: Player.Player, isTargetable: IsTargetable) != null;

    private void TryLoadSHR()
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || !SHRAbilityTriggerPatches.CanActivate(Player.Player) || !CanLoadSHR()) return;
        RpcBullet();
        shrReadyAt = Time.unscaledTime + CoolDown;
        _waveCannonAbility.SHRController?.MakeReadyFromBullet();
        SHRPlayerOptions.Send(Player.Player);
        SHRRoleNameDisplay.Refresh();
    }

    [CustomRPC]
    public static void RpcRequestSHRLoad(BulletAbility ability)
    {
        ability?.TryLoadSHR();
    }
    [CustomRPC]
    public void RpcBullet()
    {
        var cannon = GetLoadableCannon();
        if (cannon == null) return;
        _loadedCannon = cannon;
        cannon.bullet = Player;
        cannon.bulletDuration = EffectDuration;
        cannon.Timer = 0.00001f;
        if (ModeManager.IsMode(ModeId.SuperHostRoles) && Player.AmOwner) Player.Player.moveable = false;
    }
}
