using System;
using System.Collections.Generic;
using SuperNewRoles.CustomOptions;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles.Ability;
using UnityEngine;

namespace SuperNewRoles.Roles.Crewmate;

internal sealed class Marlin : RoleBase<Marlin>
{
    public override RoleId Role => RoleId.Marlin;
    public override Color32 RoleColor => new(175, 223, 228, 255);
    public override List<Func<AbilityBase>> Abilities { get; } =
        [() => new KnowOtherAbility(KnowsImpostor, () => false, _ => Palette.ImpostorRed)];
    public override QuoteMod QuoteMod => QuoteMod.ExtremeRoles;
    public override short IntroNum => 1;
    public override AssignedTeamType AssignedTeam => AssignedTeamType.Crewmate;
    public override WinnerTeamType WinnerTeam => WinnerTeamType.Crewmate;
    public override TeamTag TeamTag => TeamTag.Crewmate;
    public override RoleTag[] RoleTags { get; } = [RoleTag.Information];
    public override RoleOptionMenuType OptionTeam => RoleOptionMenuType.Crewmate;
    public override bool HiddenOption => true;
    public override RoleId[] RelatedRoleIds { get; } = [RoleId.Assassin];

    internal static bool KnowsImpostor(ExPlayerControl target)
        => target?.roleBase?.AssignedTeam == AssignedTeamType.Impostor;
}
