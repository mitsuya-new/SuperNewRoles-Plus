using System;
using System.Collections.Generic;
using HarmonyLib;
using SuperNewRoles.Events;
using SuperNewRoles.Events.PCEvents;
using SuperNewRoles.Modules;
using SuperNewRoles.Mode;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Neutral;
using UnityEngine;

namespace SuperNewRoles.Roles.Ability;

public class LadderDeathAbility : AbilityBase
{
    public int DeathChance { get; private set; }
    private Dictionary<byte, Vector3> _targetLadderData = new();
    private bool IsSHRSpelunker => ModeManager.IsMode(ModeId.SuperHostRoles)
        && (Player.Role == RoleId.Spelunker || Parent is AbilityParentModifier { ParentModifier.ModifierRole: ModifierRoleId.ModifierSpelunker });

    public LadderDeathAbility(int deathChance)
    {
        DeathChance = deathChance;
    }

    public override void AttachToLocalPlayer()
    {
        base.AttachToLocalPlayer();
        if (IsSHRSpelunker) return;
        SubscribeWithAbility(FixedUpdateEvent.Instance, OnFixedUpdate);
        SubscribeWithAbility(ClimbLadderEvent.Instance, OnClimbLadder);
    }

    public override void AttachToAlls()
    {
        if (!IsSHRSpelunker || AmongUsClient.Instance?.AmHost != true) return;
        SubscribeWithAbility(FixedUpdateEvent.Instance, OnFixedUpdate);
        SubscribeWithAbility(ClimbLadderEvent.Instance, OnClimbLadder);
        SubscribeWithAbility(WrapUpEvent.Instance, _ => ClearLadderDeathPosition());
    }

    private void OnFixedUpdate()
    {
        if (ModeManager.IsMode(ModeId.SuperHostRoles) && (MeetingHud.Instance != null || ExileController.Instance != null
            || SHRAntiBlackout.Active || !SHRGameLifecycle.IsReady || Player.Data.Disconnected)) return;
        if (Player.IsDead()) return;
        if (!_targetLadderData.TryGetValue(Player.PlayerId, out Vector3 pos)) return;
        if (Vector2.Distance(pos, Player.transform.position) >= 0.5f) return;
        if (!Player.Player.CanMove) return;

        Player.RpcCustomDeath(CustomDeathType.Suicide);
        FinalStatusManager.RpcSetFinalStatus(Player, FinalStatus.LadderDeath);
        _targetLadderData.Remove(Player.PlayerId);
    }

    public void SetLadderDeathPosition(Vector3 position)
    {
        _targetLadderData[Player.PlayerId] = position;
    }

    public void ClearLadderDeathPosition()
    {
        _targetLadderData.Remove(Player.PlayerId);
    }

    private void OnClimbLadder(ClimbLadderEventData data)
    {
        if (data.player != Player) return;
        var sourcepos = data.source.transform.position;
        var targetpos = data.source.Destination.transform.position;

        // 降りている場合
        if (sourcepos.y > targetpos.y)
        {
            // LadderDeathAbilityを持つ役職の場合
            var ladderDeathAbility = data.player.GetAbility<LadderDeathAbility>();
            if (ladderDeathAbility != null && ModHelpers.IsSuccessChance(ladderDeathAbility.DeathChance))
            {
                ladderDeathAbility.SetLadderDeathPosition(targetpos);
            }
        }
    }
}
