using System;
using System.Collections.Generic;
using System.Linq;
using SuperNewRoles.Events;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles.Ability;
using UnityEngine;

namespace SuperNewRoles.Roles.Modifiers;

internal sealed class Quarreled : ModifierBase<Quarreled>
{
    public override ModifierRoleId ModifierRole => ModifierRoleId.Quarreled;
    public override Color32 RoleColor => new(210, 105, 30, 255);
    public override QuoteMod QuoteMod => QuoteMod.SuperNewRoles;
    public override List<AssignedTeamType> AssignedTeams => [];
    public override WinnerTeamType WinnerTeam => WinnerTeamType.Neutral;
    public override RoleTag[] RoleTags => [];
    public override short IntroNum => 1;
    public override string ModifierSymbol => "○";
    public override bool HiddenOption => true;
    public override Func<ExPlayerControl, string> ModifierMark => _ => "{0}";
    public override List<Func<AbilityBase>> Abilities => [() => new QuarreledAbility()];
    public override int? NumberOfCrews => TeamCount;
    public override int? PercentageOption => TeamCount > 0 ? 100 : 0;

    [Modifier(ModifierRoleId.Quarreled)]
    public static CustomOptionCategory Category;

    [CustomOptionInt("QuarreledTeamCount", 0, 7, 1, 0, parentFieldName: nameof(Category))]
    public static int TeamCount;

    [CustomOptionBool("QuarreledOnlyCrewmate", false, parentFieldName: nameof(Category))]
    public static bool OnlyCrewmate;

    internal static void AssignPairs()
    {
        if (TeamCount <= 0 || ModHelpers.IsHnS()) return;
        var candidates = ExPlayerControl.ExPlayerControls.Where(player =>
            player?.Data != null && !player.Data.Disconnected && !player.Player.notRealPlayer
            && (!OnlyCrewmate || player.IsCrewmate())
            && (!Lovers.LoversAvoidQuarreled || !player.IsLovers())).ToList();
        for (int i = 0; i < TeamCount && candidates.Count >= 2; i++)
        {
            var first = TakeRandom();
            var second = TakeRandom();
            RpcAssignPair(first, second);
        }

        ExPlayerControl TakeRandom()
        {
            int index = ModHelpers.GetRandomIndex(candidates);
            var player = candidates[index];
            candidates.RemoveAt(index);
            return player;
        }
    }

    [CustomRPC]
    public static void RpcAssignPair(ExPlayerControl first, ExPlayerControl second)
    {
        if (first == null || second == null || first == second) return;
        first.SetModifierRole(ModifierRoleId.Quarreled);
        second.SetModifierRole(ModifierRoleId.Quarreled);
        first.GetAbility<QuarreledAbility>().Partner = second;
        second.GetAbility<QuarreledAbility>().Partner = first;
    }

    internal static string MarkFor(ExPlayerControl observer, ExPlayerControl subject)
    {
        var partner = observer?.GetAbility<QuarreledAbility>()?.Partner;
        return partner != null && (observer == subject || partner == subject)
            ? ModHelpers.Cs(Instance.RoleColor, Instance.ModifierSymbol) : "";
    }

    internal static ExPlayerControl[] WinningPair()
    {
        foreach (var first in ExPlayerControl.ExPlayerControls)
        {
            var second = first.GetAbility<QuarreledAbility>()?.Partner;
            if (second != null && first.PlayerId < second.PlayerId
                && second.GetAbility<QuarreledAbility>()?.Partner == first
                && IsEligibleDeath(first) && IsEligibleDeath(second))
                return [first, second];
        }
        return [];
    }

    private static bool IsEligibleDeath(ExPlayerControl player)
        => player.Data != null && player.IsDead() && !player.Data.Disconnected
            && player.FinalStatus is not (FinalStatus.Disconnect or FinalStatus.Suicide or FinalStatus.SelfBomb
                or FinalStatus.SheriffSuicide or FinalStatus.GuesserMisFire or FinalStatus.SheriffMisFire or FinalStatus.LoversSuicide)
            && (!MurderDataManager.TryGetMurderData(player, out var death) || death.Killer != player);
}

internal sealed class QuarreledAbility : AbilityBase
{
    internal ExPlayerControl Partner { get; set; }

    public override void AttachToAlls() => SubscribeWithAbility(NameTextUpdateEvent.Instance, data =>
    {
        if (data.Player == Player)
            NameText.AddNameText(Player, Quarreled.MarkFor(ExPlayerControl.LocalPlayer, Player));
    });
}
