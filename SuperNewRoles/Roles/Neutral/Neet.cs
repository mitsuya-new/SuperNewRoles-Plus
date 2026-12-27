using System;
using System.Collections.Generic;
using AmongUs.GameOptions;
using SuperNewRoles.CustomOptions;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles.Ability;
using UnityEngine;

namespace SuperNewRoles.Roles.Neutral;

internal sealed class Neet : RoleBase<Neet>
{
    public override RoleId Role => RoleId.Neet;
    public override Color32 RoleColor => new(127, 127, 127, 255);
    public override List<Func<AbilityBase>> Abilities { get; } =
    [
        () => new CustomTaskAbility(isTaskTrigger: () => false, countsForCrewWin: () => false,
            taskOptions: () => new TaskOptionData(0, 0, 0)),
        () => new CanUseReportButtonAbility(() => false),
        () => new CanUseEmergencyButtonAbility(() => false, () => ModTranslation.GetString("NeetCannotUseEmergency")),
        () => new DeviceCanUseAbility(() => DeviceTypeFlag.All),
        () => new SabotageCanUseAbility(() => SabotageType.All),
    ];
    public override QuoteMod QuoteMod => QuoteMod.ExtremeRoles;
    public override RoleTypes IntroSoundType => RoleTypes.Shapeshifter;
    public override short IntroNum => 1;
    public override AssignedTeamType AssignedTeam => AssignedTeamType.Neutral;
    public override WinnerTeamType WinnerTeam => WinnerTeamType.Neutral;
    public override TeamTag TeamTag => TeamTag.Neutral;
    public override RoleTag[] RoleTags { get; } = [];
    public override RoleOptionMenuType OptionTeam => RoleOptionMenuType.Neutral;

    [CustomOptionBool("NeetIsAdditionalWin", false, translationName: "AdditionalWin")]
    public static bool NeetIsAdditionalWin;
}
