using System;
using System.Collections.Generic;
using AmongUs.GameOptions;
using SuperNewRoles.CustomOptions;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.Assignment;
using UnityEngine;

namespace SuperNewRoles.Roles.Impostor;

internal sealed class Assassin : RoleBase<Assassin>, IAssignmentSet
{
    public override RoleId Role => RoleId.Assassin;
    public override Color32 RoleColor => Palette.ImpostorRed;
    public override List<Func<AbilityBase>> Abilities { get; } = [() => new AssassinAbility()];
    public override QuoteMod QuoteMod => QuoteMod.ExtremeRoles;
    public override RoleTypes IntroSoundType => RoleTypes.Impostor;
    public override short IntroNum => 1;
    public override AssignedTeamType AssignedTeam => AssignedTeamType.Impostor;
    public override WinnerTeamType WinnerTeam => WinnerTeamType.Impostor;
    public override TeamTag TeamTag => TeamTag.Impostor;
    public override RoleTag[] RoleTags { get; } = [RoleTag.SpecialKiller];
    public override RoleOptionMenuType OptionTeam => RoleOptionMenuType.Impostor;
    public override RoleId[] RelatedRoleIds { get; } = [RoleId.Marlin];

    IReadOnlyList<AssignmentSlot> IAssignmentSet.Partners { get; } = [new(RoleId.Marlin, AssignedTeamType.Crewmate)];
}
